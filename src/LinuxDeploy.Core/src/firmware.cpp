#include "linuxdeploy/firmware.h"

#include <windows.h>

#include <algorithm>
#include <cstring>
#include <cwchar>
#include <vector>

namespace {

// EFI_GLOBAL_VARIABLE, the namespace of the boot variables.
const wchar_t kGlobalVariable[] = L"{8BE4DF61-93CA-11D2-AA0D-00E098032B8C}";

const uint32_t kLoadOptionActive = 0x00000001;

// Device path node types used here (UEFI specification, chapter 10).
const uint8_t kMediaDevicePath = 0x04;
const uint8_t kHardDriveSubType = 0x01;
const uint8_t kFilePathSubType = 0x04;
const uint8_t kEndDevicePath = 0x7F;
const uint8_t kEndEntireSubType = 0xFF;

const size_t kHardDriveNodeSize = 42;
const size_t kSignatureOffset = 24;
const uint8_t kPartitionFormatGpt = 0x02;
const uint8_t kSignatureTypeGuid = 0x02;

// Option numbers looked at besides the ones in the boot order. Firmware
// and operating systems hand out numbers from zero upwards.
const uint16_t kScanLimit = 0x0100;

const size_t kMaxVariableSize = 8192;

void Append16(std::vector<uint8_t>& out, uint16_t value) {
    out.push_back(static_cast<uint8_t>(value & 0xFF));
    out.push_back(static_cast<uint8_t>(value >> 8));
}

void Append32(std::vector<uint8_t>& out, uint32_t value) {
    Append16(out, static_cast<uint16_t>(value & 0xFFFF));
    Append16(out, static_cast<uint16_t>(value >> 16));
}

void Append64(std::vector<uint8_t>& out, uint64_t value) {
    Append32(out, static_cast<uint32_t>(value & 0xFFFFFFFF));
    Append32(out, static_cast<uint32_t>(value >> 32));
}

// Appends the text as UTF-16 with its terminator.
void AppendText(std::vector<uint8_t>& out, const wchar_t* text) {
    for (const wchar_t* c = text; *c != L'\0'; ++c) {
        Append16(out, static_cast<uint16_t>(*c));
    }
    Append16(out, 0);
}

bool ValidTarget(const ld_boot_target* target) {
    return target != nullptr && target->struct_size == sizeof(ld_boot_target) &&
           target->partition_number != 0 && target->size_lba != 0;
}

bool BuildOption(const wchar_t* description,
                 const ld_boot_target* target,
                 const wchar_t* loader_path,
                 std::vector<uint8_t>& option) {
    if (description == nullptr || loader_path == nullptr || !ValidTarget(target)) {
        return false;
    }

    const size_t path_bytes = (std::wcslen(loader_path) + 1) * 2;
    if (std::wcslen(description) > 128 || path_bytes > 1024) {
        return false;
    }

    std::vector<uint8_t> path;
    path.push_back(kMediaDevicePath);
    path.push_back(kHardDriveSubType);
    Append16(path, static_cast<uint16_t>(kHardDriveNodeSize));
    Append32(path, target->partition_number);
    Append64(path, target->start_lba);
    Append64(path, target->size_lba);
    path.insert(path.end(), target->partition_guid, target->partition_guid + 16);
    path.push_back(kPartitionFormatGpt);
    path.push_back(kSignatureTypeGuid);

    path.push_back(kMediaDevicePath);
    path.push_back(kFilePathSubType);
    Append16(path, static_cast<uint16_t>(4 + path_bytes));
    AppendText(path, loader_path);

    path.push_back(kEndDevicePath);
    path.push_back(kEndEntireSubType);
    Append16(path, 4);

    option.clear();
    Append32(option, kLoadOptionActive);
    Append16(option, static_cast<uint16_t>(path.size()));
    AppendText(option, description);
    option.insert(option.end(), path.begin(), path.end());
    return true;
}

// Firmware variables can only be touched with this privilege, which an
// elevated process holds but has to switch on.
bool EnablePrivilege() {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &token)) {
        return false;
    }

    TOKEN_PRIVILEGES privileges = {};
    privileges.PrivilegeCount = 1;
    privileges.Privileges[0].Attributes = SE_PRIVILEGE_ENABLED;
    bool enabled = false;
    if (LookupPrivilegeValueW(nullptr, SE_SYSTEM_ENVIRONMENT_NAME, &privileges.Privileges[0].Luid) &&
        AdjustTokenPrivileges(token, FALSE, &privileges, 0, nullptr, nullptr)) {
        // The call succeeds even when the privilege is not held.
        enabled = GetLastError() == ERROR_SUCCESS;
    }

    CloseHandle(token);
    return enabled;
}

void OptionName(uint16_t number, wchar_t name[9]) {
    swprintf_s(name, 9, L"Boot%04X", number);
}

enum class ReadResult { kFound, kMissing, kFailed };

ReadResult ReadVariable(const wchar_t* name, std::vector<uint8_t>& value) {
    value.assign(kMaxVariableSize, 0);
    SetLastError(ERROR_SUCCESS);
    const DWORD size = GetFirmwareEnvironmentVariableW(name, kGlobalVariable, value.data(),
                                                       static_cast<DWORD>(value.size()));
    if (size == 0) {
        const DWORD error = GetLastError();
        value.clear();
        if (error == ERROR_ENVVAR_NOT_FOUND) {
            return ReadResult::kMissing;
        }
        // Larger than anything read here: it exists, which is all the
        // callers need to know, and its content is treated as unknown.
        return error == ERROR_INSUFFICIENT_BUFFER ? ReadResult::kFound : ReadResult::kFailed;
    }

    value.resize(size);
    return ReadResult::kFound;
}

bool WriteVariable(const wchar_t* name, const uint8_t* data, size_t size) {
    return SetFirmwareEnvironmentVariableW(name, kGlobalVariable, const_cast<uint8_t*>(data),
                                           static_cast<DWORD>(size)) != FALSE;
}

// Deleting a variable that is already gone counts as success.
bool DeleteVariable(const wchar_t* name) {
    if (SetFirmwareEnvironmentVariableW(name, kGlobalVariable, nullptr, 0)) {
        return true;
    }
    return GetLastError() == ERROR_ENVVAR_NOT_FOUND;
}

bool ReadBootOrder(std::vector<uint16_t>& order) {
    std::vector<uint8_t> raw;
    const ReadResult result = ReadVariable(L"BootOrder", raw);
    order.clear();
    if (result == ReadResult::kFailed) {
        return false;
    }

    for (size_t i = 0; i + 1 < raw.size(); i += 2) {
        order.push_back(static_cast<uint16_t>(raw[i] | (raw[i + 1] << 8)));
    }
    return true;
}

bool WriteBootOrder(const std::vector<uint16_t>& order) {
    std::vector<uint8_t> raw;
    for (uint16_t number : order) {
        Append16(raw, number);
    }
    // An empty boot order would leave the computer with nothing to start.
    return !raw.empty() && WriteVariable(L"BootOrder", raw.data(), raw.size());
}

// Rewrites the boot order without the given numbers, if any of them is in it.
bool RemoveFromBootOrder(const std::vector<uint16_t>& numbers) {
    std::vector<uint16_t> order;
    if (!ReadBootOrder(order)) {
        return false;
    }

    std::vector<uint16_t> kept;
    for (uint16_t number : order) {
        if (std::find(numbers.begin(), numbers.end(), number) == numbers.end()) {
            kept.push_back(number);
        }
    }

    return kept.size() == order.size() || WriteBootOrder(kept);
}

// True when the option's device path names the partition by its identifier.
bool OptionStartsFrom(const std::vector<uint8_t>& option, const uint8_t* partition_guid) {
    const size_t header = 6;
    if (option.size() < header + 2) {
        return false;
    }

    const size_t path_length = static_cast<size_t>(option[4] | (option[5] << 8));

    // The description is UTF-16 and ends with a zero character.
    size_t position = header;
    while (position + 1 < option.size() && (option[position] != 0 || option[position + 1] != 0)) {
        position += 2;
    }
    position += 2;
    if (position > option.size() || path_length > option.size() - position) {
        return false;
    }

    const size_t end = position + path_length;
    while (position + 4 <= end) {
        const uint8_t type = option[position];
        const uint8_t sub_type = option[position + 1];
        const size_t length = static_cast<size_t>(option[position + 2] | (option[position + 3] << 8));
        if (length < 4 || length > end - position) {
            return false;
        }

        if (type == kEndDevicePath) {
            return false;
        }

        if (type == kMediaDevicePath && sub_type == kHardDriveSubType && length >= kHardDriveNodeSize &&
            option[position + 41] == kSignatureTypeGuid &&
            std::memcmp(&option[position + kSignatureOffset], partition_guid, 16) == 0) {
            return true;
        }

        position += length;
    }

    return false;
}

}  // namespace

ld_status __cdecl ld_boot_option_build(const wchar_t* description,
                                      const ld_boot_target* target,
                                      const wchar_t* loader_path,
                                      uint8_t* buffer,
                                      uint32_t capacity,
                                      uint32_t* size) {
    if (size == nullptr || (buffer == nullptr && capacity != 0)) {
        return LD_ERROR_INVALID_ARGUMENT;
    }

    try {
        std::vector<uint8_t> option;
        if (!BuildOption(description, target, loader_path, option)) {
            return LD_ERROR_INVALID_ARGUMENT;
        }

        *size = static_cast<uint32_t>(option.size());
        if (option.size() > capacity) {
            return LD_ERROR_BUFFER_TOO_SMALL;
        }

        std::memcpy(buffer, option.data(), option.size());
        return LD_OK;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}

ld_status __cdecl ld_boot_entry_create(const wchar_t* description,
                                      const ld_boot_target* target,
                                      const wchar_t* loader_path,
                                      uint16_t* number) {
    if (number == nullptr) {
        return LD_ERROR_INVALID_ARGUMENT;
    }

    try {
        std::vector<uint8_t> option;
        if (!BuildOption(description, target, loader_path, option)) {
            return LD_ERROR_INVALID_ARGUMENT;
        }

        if (!EnablePrivilege()) {
            return LD_ERROR_ACCESS_DENIED;
        }

        // A number the boot order names is never taken, even when no option
        // has it any more: the installer would become a permanent choice.
        std::vector<uint16_t> order;
        if (!ReadBootOrder(order)) {
            return LD_ERROR_INTERNAL;
        }

        std::vector<uint8_t> existing;
        for (uint16_t candidate = 0; candidate < kScanLimit; ++candidate) {
            if (std::find(order.begin(), order.end(), candidate) != order.end()) {
                continue;
            }

            wchar_t name[9];
            OptionName(candidate, name);
            const ReadResult result = ReadVariable(name, existing);
            if (result == ReadResult::kFailed) {
                return LD_ERROR_INTERNAL;
            }

            if (result == ReadResult::kMissing) {
                if (!WriteVariable(name, option.data(), option.size())) {
                    return LD_ERROR_INTERNAL;
                }

                *number = candidate;
                return LD_OK;
            }
        }

        return LD_ERROR_INTERNAL;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}

ld_status __cdecl ld_boot_entry_delete(uint16_t number) {
    try {
        if (!EnablePrivilege()) {
            return LD_ERROR_ACCESS_DENIED;
        }

        // Out of the boot order first, so the order never names a missing option.
        if (!RemoveFromBootOrder(std::vector<uint16_t>{number})) {
            return LD_ERROR_INTERNAL;
        }

        wchar_t name[9];
        OptionName(number, name);
        return DeleteVariable(name) ? LD_OK : LD_ERROR_INTERNAL;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}

ld_status __cdecl ld_boot_next_set(uint16_t number) {
    try {
        if (!EnablePrivilege()) {
            return LD_ERROR_ACCESS_DENIED;
        }

        const uint8_t value[2] = {static_cast<uint8_t>(number & 0xFF), static_cast<uint8_t>(number >> 8)};
        return WriteVariable(L"BootNext", value, sizeof(value)) ? LD_OK : LD_ERROR_INTERNAL;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}

ld_status __cdecl ld_boot_next_clear(void) {
    try {
        if (!EnablePrivilege()) {
            return LD_ERROR_ACCESS_DENIED;
        }

        return DeleteVariable(L"BootNext") ? LD_OK : LD_ERROR_INTERNAL;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}

ld_status __cdecl ld_boot_entries_delete_for_partition(const uint8_t* partition_guid, uint32_t* removed) {
    if (partition_guid == nullptr || removed == nullptr) {
        return LD_ERROR_INVALID_ARGUMENT;
    }

    *removed = 0;
    const uint8_t zero[16] = {};
    if (std::memcmp(partition_guid, zero, sizeof(zero)) == 0) {
        return LD_ERROR_INVALID_ARGUMENT;
    }

    try {
        if (!EnablePrivilege()) {
            return LD_ERROR_ACCESS_DENIED;
        }

        std::vector<uint16_t> candidates;
        if (!ReadBootOrder(candidates)) {
            return LD_ERROR_INTERNAL;
        }
        for (uint16_t number = 0; number < kScanLimit; ++number) {
            if (std::find(candidates.begin(), candidates.end(), number) == candidates.end()) {
                candidates.push_back(number);
            }
        }

        std::vector<uint16_t> matches;
        std::vector<uint8_t> option;
        for (uint16_t number : candidates) {
            wchar_t name[9];
            OptionName(number, name);
            if (ReadVariable(name, option) == ReadResult::kFound && OptionStartsFrom(option, partition_guid)) {
                matches.push_back(number);
            }
        }

        if (matches.empty()) {
            return LD_OK;
        }

        if (!RemoveFromBootOrder(matches)) {
            return LD_ERROR_INTERNAL;
        }

        ld_status status = LD_OK;
        for (uint16_t number : matches) {
            wchar_t name[9];
            OptionName(number, name);
            if (DeleteVariable(name)) {
                ++*removed;
            } else {
                status = LD_ERROR_INTERNAL;
            }
        }

        return status;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}
