// The small part of the UEFI specification the boot menu uses. Written out
// here so that the program builds with Visual Studio alone. Order and size
// of every member are fixed by the specification; members the menu does not
// call are kept as plain pointers.
#pragma once

#include <cstddef>
#include <cstdint>

namespace efi {

using Status = std::uint64_t;
using Handle = void*;
using Event = void*;
using Char16 = wchar_t;

constexpr Status Success = 0;
constexpr Status ErrorBit = 1ull << 63;
constexpr Status LoadError = ErrorBit | 1;
constexpr Status NotFound = ErrorBit | 14;

constexpr bool Failed(Status status) { return (status & ErrorBit) != 0; }

struct Guid {
    std::uint32_t a;
    std::uint16_t b;
    std::uint16_t c;
    std::uint8_t d[8];
};

constexpr Guid LoadedImageGuid{0x5B1B31A1, 0x9562, 0x11D2, {0x8E, 0x3F, 0x00, 0xA0, 0xC9, 0x69, 0x72, 0x3B}};
constexpr Guid DevicePathGuid{0x09576E91, 0x6D3F, 0x11D2, {0x8E, 0x39, 0x00, 0xA0, 0xC9, 0x69, 0x72, 0x3B}};
constexpr Guid FileSystemGuid{0x964E5B22, 0x6459, 0x11D2, {0x8E, 0x39, 0x00, 0xA0, 0xC9, 0x69, 0x72, 0x3B}};
constexpr Guid GraphicsGuid{0x9042A9DE, 0x23DC, 0x4A38, {0x96, 0xFB, 0x7A, 0xDE, 0xD0, 0x80, 0x51, 0x6A}};
constexpr Guid PointerGuid{0x31878C87, 0x0B75, 0x11D5, {0x9A, 0x4F, 0x00, 0x90, 0x27, 0x3F, 0xC1, 0x4D}};
constexpr Guid AbsolutePointerGuid{0x8D59D32B, 0xC655, 0x4AE9, {0x9B, 0x15, 0xF2, 0x59, 0x04, 0x99, 0x2A, 0x43}};
constexpr Guid Acpi20Guid{0x8868E871, 0xE4F1, 0x11D3, {0xBC, 0x22, 0x00, 0x80, 0xC7, 0x3C, 0x88, 0x81}};

struct TableHeader {
    std::uint64_t signature;
    std::uint32_t revision;
    std::uint32_t headerSize;
    std::uint32_t crc32;
    std::uint32_t reserved;
};

struct InputKey {
    std::uint16_t scanCode;
    Char16 character;
};

struct TextInput {
    Status (*reset)(TextInput*, bool extended);
    Status (*readKey)(TextInput*, InputKey*);
    Event waitForKey;
};

#pragma pack(push, 1)
struct DevicePath {
    std::uint8_t type;
    std::uint8_t subType;
    std::uint8_t length[2];
};

struct HardDriveNode {
    DevicePath header;
    std::uint32_t partition;
    std::uint64_t start;
    std::uint64_t size;
    std::uint8_t signature[16];
    std::uint8_t format;
    std::uint8_t signatureType;
};
#pragma pack(pop)

struct BootServices {
    TableHeader header;
    void* taskPriority[2];
    void* allocatePages;
    void* freePages;
    void* getMemoryMap;
    Status (*allocatePool)(std::uint32_t type, std::size_t size, void** buffer);
    Status (*freePool)(void* buffer);
    void* events[6];
    void* protocolInterfaces[3];
    Status (*handleProtocol)(Handle, const Guid*, void** protocol);
    void* reserved;
    void* registerProtocolNotify;
    void* locateHandle;
    void* locateDevicePath;
    void* installConfigurationTable;
    Status (*loadImage)(bool bootPolicy, Handle parent, DevicePath*, void* source, std::size_t size, Handle* image);
    Status (*startImage)(Handle image, std::size_t* exitDataSize, Char16** exitData);
    void* exit;
    Status (*unloadImage)(Handle image);
    void* exitBootServices;
    void* getNextMonotonicCount;
    Status (*stall)(std::size_t microseconds);
    Status (*setWatchdogTimer)(std::size_t seconds, std::uint64_t code, std::size_t dataSize, Char16* data);
    Status (*connectController)(Handle controller, Handle* drivers, DevicePath* remaining, bool recursive);
    void* disconnectController;
    void* openProtocol[3];
    void* protocolsPerHandle;
    Status (*locateHandleBuffer)(std::uint32_t searchType, const Guid*, void* key, std::size_t* count, Handle** handles);
    Status (*locateProtocol)(const Guid*, void* registration, void** protocol);
};
static_assert(offsetof(BootServices, handleProtocol) == 152);
static_assert(offsetof(BootServices, loadImage) == 200);
static_assert(offsetof(BootServices, stall) == 248);
static_assert(offsetof(BootServices, locateProtocol) == 320);

struct RuntimeServices {
    TableHeader header;
    void* time[4];
    void* virtualMemory[2];
    void* variables[3];
    void* getNextHighMonotonicCount;
    void (*resetSystem)(std::uint32_t type, Status, std::size_t dataSize, void* data);
};
static_assert(offsetof(RuntimeServices, resetSystem) == 104);

struct ConfigurationTable {
    Guid guid;
    void* table;
};

struct SystemTable {
    TableHeader header;
    Char16* firmwareVendor;
    std::uint32_t firmwareRevision;
    Handle consoleInHandle;
    TextInput* consoleIn;
    Handle consoleOutHandle;
    void* consoleOut;
    Handle standardErrorHandle;
    void* standardError;
    RuntimeServices* runtime;
    BootServices* boot;
    std::size_t tableCount;
    ConfigurationTable* tables;
};
static_assert(offsetof(SystemTable, boot) == 96);

struct LoadedImage {
    std::uint32_t revision;
    Handle parent;
    SystemTable* system;
    Handle device;
    DevicePath* filePath;
    void* reserved;
    std::uint32_t loadOptionsSize;
    void* loadOptions;
};

struct File {
    std::uint64_t revision;
    Status (*open)(File*, File** opened, const Char16* name, std::uint64_t mode, std::uint64_t attributes);
    Status (*close)(File*);
    void* remove;
    Status (*read)(File*, std::size_t* size, void* buffer);
    void* write;
    Status (*getPosition)(File*, std::uint64_t*);
    Status (*setPosition)(File*, std::uint64_t);
};

struct FileSystem {
    std::uint64_t revision;
    Status (*openVolume)(FileSystem*, File** root);
};

struct GraphicsMode {
    std::uint32_t version;
    std::uint32_t width;
    std::uint32_t height;
};

struct GraphicsState {
    std::uint32_t maxMode;
    std::uint32_t mode;
    GraphicsMode* info;
};

enum class Blt : std::uint32_t { Fill = 0, FromScreen = 1, ToScreen = 2 };

struct Graphics {
    void* queryMode;
    void* setMode;
    Status (*blt)(Graphics*, std::uint32_t* buffer, Blt operation, std::size_t sourceX, std::size_t sourceY,
        std::size_t targetX, std::size_t targetY, std::size_t width, std::size_t height, std::size_t stride);
    GraphicsState* state;
};

struct PointerMode {
    std::uint64_t resolutionX;
    std::uint64_t resolutionY;
};

struct PointerState {
    std::int32_t x;
    std::int32_t y;
    std::int32_t z;
    bool left;
    bool right;
};

struct Pointer {
    void* reset;
    Status (*getState)(Pointer*, PointerState*);
    Event waitForInput;
    PointerMode* mode;
};

struct AbsolutePointerMode {
    std::uint64_t minX, minY, minZ;
    std::uint64_t maxX, maxY, maxZ;
};

struct AbsolutePointerState {
    std::uint64_t x, y, z;
    std::uint32_t buttons;
};

struct AbsolutePointer {
    void* reset;
    Status (*getState)(AbsolutePointer*, AbsolutePointerState*);
    Event waitForInput;
    AbsolutePointerMode* mode;
};

}  // namespace efi
