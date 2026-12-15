#include "firmware.h"

#include <intrin.h>

// There is no C runtime here, but the compiler may still call these.
extern "C" int _fltused = 0;

extern "C" void* memset(void*, int, std::size_t);
extern "C" void* memcpy(void*, const void*, std::size_t);
#pragma function(memset, memcpy)
extern "C" void* memset(void* target, int value, std::size_t size) {
    __stosb(static_cast<unsigned char*>(target), static_cast<unsigned char>(value), size);
    return target;
}

extern "C" void* memcpy(void* target, const void* source, std::size_t size) {
    __movsb(static_cast<unsigned char*>(target), static_cast<const unsigned char*>(source), size);
    return target;
}

namespace firmware {

efi::SystemTable* System;
efi::BootServices* Boot;

namespace {

constexpr std::uint32_t LoaderData = 2;
constexpr std::uint32_t ByProtocol = 2;
constexpr std::uint64_t OpenForReading = 1;

efi::Handle Self;
std::uint64_t FirstTick;
double TicksPerMillisecond;

template <typename T>
T* Protocol(efi::Handle handle, const efi::Guid& guid) {
    void* found = nullptr;
    return efi::Failed(Boot->handleProtocol(handle, &guid, &found)) ? nullptr : static_cast<T*>(found);
}

bool Same(const void* left, const void* right, std::size_t size) {
    auto a = static_cast<const std::uint8_t*>(left);
    auto b = static_cast<const std::uint8_t*>(right);
    for (std::size_t i = 0; i < size; i++) {
        if (a[i] != b[i]) return false;
    }
    return true;
}

std::size_t Length(const efi::DevicePath* node) { return node->length[0] | (node->length[1] << 8); }

bool IsEnd(const efi::DevicePath* node) { return node->type == 0x7F || Length(node) < sizeof(efi::DevicePath); }

const efi::DevicePath* Next(const efi::DevicePath* node) {
    return reinterpret_cast<const efi::DevicePath*>(reinterpret_cast<const std::uint8_t*>(node) + Length(node));
}

efi::Handle FindPartition(const efi::Guid& id) {
    std::size_t count = 0;
    efi::Handle* handles = nullptr;
    if (efi::Failed(Boot->locateHandleBuffer(ByProtocol, &efi::DevicePathGuid, nullptr, &count, &handles))) return nullptr;
    for (std::size_t i = 0; i < count; i++) {
        auto node = static_cast<const efi::DevicePath*>(Protocol<efi::DevicePath>(handles[i], efi::DevicePathGuid));
        for (; node != nullptr && !IsEnd(node); node = Next(node)) {
            if (node->type != 4 || node->subType != 1) continue;
            // The partition itself, not something further down its path.
            auto drive = reinterpret_cast<const efi::HardDriveNode*>(node);
            if (drive->signatureType == 2 && Same(drive->signature, &id, sizeof(id)) && IsEnd(Next(node))) return handles[i];
        }
    }
    return nullptr;
}

// The device's path with a file name added to its end.
efi::DevicePath* FilePath(efi::Handle device, const wchar_t* path) {
    auto base = Protocol<efi::DevicePath>(device, efi::DevicePathGuid);
    if (base == nullptr) return nullptr;
    const efi::DevicePath* end = base;
    while (!IsEnd(end)) end = Next(end);
    std::size_t baseSize = reinterpret_cast<const std::uint8_t*>(end) - reinterpret_cast<const std::uint8_t*>(base);
    std::size_t nameSize = 2;
    for (const wchar_t* c = path; *c != 0; c++) nameSize += 2;

    std::size_t nodeSize = sizeof(efi::DevicePath) + nameSize;
    auto full = static_cast<std::uint8_t*>(Allocate(baseSize + nodeSize + sizeof(efi::DevicePath)));
    if (full == nullptr) return nullptr;
    memcpy(full, base, baseSize);
    const efi::DevicePath node{4, 4, {static_cast<std::uint8_t>(nodeSize), static_cast<std::uint8_t>(nodeSize >> 8)}};
    memcpy(full + baseSize, &node, sizeof(node));
    memcpy(full + baseSize + sizeof(node), path, nameSize);
    const efi::DevicePath last{0x7F, 0xFF, {sizeof(efi::DevicePath), 0}};
    memcpy(full + baseSize + nodeSize, &last, sizeof(last));
    return reinterpret_cast<efi::DevicePath*>(full);
}

efi::Handle OwnDevice() {
    auto loaded = Protocol<efi::LoadedImage>(Self, efi::LoadedImageGuid);
    return loaded == nullptr ? nullptr : loaded->device;
}

efi::File* Open(const wchar_t* path) {
    efi::Handle device = OwnDevice();
    auto volume = device == nullptr ? nullptr : Protocol<efi::FileSystem>(device, efi::FileSystemGuid);
    efi::File* root = nullptr;
    if (volume == nullptr || efi::Failed(volume->openVolume(volume, &root))) return nullptr;
    efi::File* file = nullptr;
    efi::Status status = root->open(root, &file, path, OpenForReading, 0);
    root->close(root);
    return efi::Failed(status) ? nullptr : file;
}

}  // namespace

void Initialize(efi::Handle image, efi::SystemTable* system) {
    Self = image;
    System = system;
    Boot = system->boot;
    FirstTick = __rdtsc();
    // A wait can take longer than asked for, never shorter, so the shortest
    // of several is the right one. Measuring too long would slow down every
    // movement.
    std::uint64_t shortest = ~0ull;
    for (int i = 0; i < 5; i++) {
        std::uint64_t start = __rdtsc();
        Boot->stall(2000);
        std::uint64_t ticks = __rdtsc() - start;
        if (ticks < shortest) shortest = ticks;
    }
    TicksPerMillisecond = static_cast<double>(shortest) / 2.0;
    if (TicksPerMillisecond < 1.0) TicksPerMillisecond = 1.0;
}

void* Allocate(std::size_t size) {
    void* buffer = nullptr;
    if (efi::Failed(Boot->allocatePool(LoaderData, size, &buffer))) return nullptr;
    memset(buffer, 0, size);
    return buffer;
}

double Now() { return static_cast<double>(__rdtsc() - FirstTick) / TicksPerMillisecond; }

Data ReadFile(const wchar_t* path) {
    Data data;
    efi::File* file = Open(path);
    if (file == nullptr) return data;
    std::uint64_t size = 0;
    if (!efi::Failed(file->setPosition(file, ~0ull)) && !efi::Failed(file->getPosition(file, &size)) &&
        size > 0 && size < (64u << 20) && !efi::Failed(file->setPosition(file, 0))) {
        auto bytes = static_cast<std::uint8_t*>(Allocate(size + 1));
        std::size_t read = size;
        if (bytes != nullptr && !efi::Failed(file->read(file, &read, bytes)) && read == size) {
            data.bytes = bytes;
            data.size = size;
        }
    }
    file->close(file);
    return data;
}

bool FileExists(const wchar_t* path) {
    efi::File* file = Open(path);
    if (file == nullptr) return false;
    file->close(file);
    return true;
}

efi::Status Start(const wchar_t* path, const efi::Guid* partition, wchar_t* options) {
    efi::Handle device = partition == nullptr ? OwnDevice() : FindPartition(*partition);
    if (device == nullptr) return efi::NotFound;
    // A firmware in a hurry leaves the file system of partitions it did not
    // start from alone.
    Boot->connectController(device, nullptr, nullptr, true);
    efi::DevicePath* file = FilePath(device, path);
    if (file == nullptr) return efi::NotFound;

    efi::Handle image = nullptr;
    efi::Status status = Boot->loadImage(false, Self, file, nullptr, 0, &image);
    if (efi::Failed(status)) {
        if (image != nullptr) Boot->unloadImage(image);
        return status;
    }
    if (options != nullptr) {
        auto loaded = Protocol<efi::LoadedImage>(image, efi::LoadedImageGuid);
        if (loaded == nullptr) return efi::LoadError;
        std::uint32_t size = 2;
        for (const wchar_t* c = options; *c != 0; c++) size += 2;
        loaded->loadOptions = options;
        loaded->loadOptionsSize = size;
    }
    status = Boot->startImage(image, nullptr, nullptr);
    return efi::Failed(status) ? status : efi::LoadError;
}

bool LogoArea(Area& area) {
    const std::uint8_t* root = nullptr;
    for (std::size_t i = 0; i < System->tableCount; i++) {
        if (Same(&System->tables[i].guid, &efi::Acpi20Guid, sizeof(efi::Guid))) {
            root = static_cast<const std::uint8_t*>(System->tables[i].table);
        }
    }
    if (root == nullptr) return false;

    auto read32 = [](const std::uint8_t* at) { return *reinterpret_cast<const __unaligned std::uint32_t*>(at); };
    auto read64 = [](const std::uint8_t* at) { return *reinterpret_cast<const __unaligned std::uint64_t*>(at); };
    auto list = reinterpret_cast<const std::uint8_t*>(read64(root + 24));
    if (list == nullptr || !Same(list, "XSDT", 4)) return false;
    for (std::uint32_t at = 36; at + 8 <= read32(list + 4); at += 8) {
        auto table = reinterpret_cast<const std::uint8_t*>(read64(list + at));
        if (table == nullptr || !Same(table, "BGRT", 4) || read32(table + 4) < 56) continue;
        auto bitmap = reinterpret_cast<const std::uint8_t*>(read64(table + 40));
        if (bitmap == nullptr || !Same(bitmap, "BM", 2)) return false;
        area.x = static_cast<int>(read32(table + 48));
        area.y = static_cast<int>(read32(table + 52));
        area.width = static_cast<int>(read32(bitmap + 18));
        area.height = static_cast<int>(read32(bitmap + 22));
        if (area.height < 0) area.height = -area.height;
        return area.width > 0 && area.height > 0;
    }
    return false;
}

void ShutDown() {
    System->runtime->resetSystem(2, efi::Success, 0, nullptr);
    for (;;) __halt();
}

void Restart() {
    System->runtime->resetSystem(0, efi::Success, 0, nullptr);
    for (;;) __halt();
}

}  // namespace firmware
