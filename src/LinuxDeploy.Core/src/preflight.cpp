#include "linuxdeploy/preflight.h"

#include <windows.h>

#include <objbase.h>
#include <propsys.h>
#include <shobjidl.h>
#include <winioctl.h>

#include <string>
#include <vector>

#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "propsys.lib")
#pragma comment(lib, "shell32.lib")

namespace {

// EFI system partition type, C12A7328-F81F-11D2-BA4B-00A0C93EC93B.
constexpr GUID kEspPartitionType = {
    0xc12a7328, 0xf81f, 0x11d2, {0xba, 0x4b, 0x00, 0xa0, 0xc9, 0x3e, 0xc9, 0x3b}};

class FileHandle {
public:
    explicit FileHandle(HANDLE handle) : handle_(handle) {}
    ~FileHandle() {
        if (valid()) {
            CloseHandle(handle_);
        }
    }
    FileHandle(const FileHandle&) = delete;
    FileHandle& operator=(const FileHandle&) = delete;

    bool valid() const { return handle_ != INVALID_HANDLE_VALUE; }
    HANDLE get() const { return handle_; }

private:
    HANDLE handle_;
};

// Opens a device for metadata queries only. Requesting no access rights is
// what lets these queries work without elevation.
FileHandle OpenDeviceForQuery(const std::wstring& path) {
    return FileHandle(CreateFileW(path.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                                  OPEN_EXISTING, 0, nullptr));
}

// Returns the drive holding Windows, such as L"C:".
std::wstring SystemDrive() {
    wchar_t directory[MAX_PATH] = {};
    const UINT length = GetWindowsDirectoryW(directory, MAX_PATH);
    if (length < 2 || length >= MAX_PATH || directory[1] != L':') {
        return L"C:";
    }
    return std::wstring(directory, 2);
}

ld_tristate ReadRegistryFlag(const wchar_t* key, const wchar_t* value) {
    DWORD data = 0;
    DWORD size = sizeof(data);
    const LSTATUS status =
        RegGetValueW(HKEY_LOCAL_MACHINE, key, value, RRF_RT_REG_DWORD, nullptr, &data, &size);
    if (status != ERROR_SUCCESS) {
        return LD_UNKNOWN;
    }
    return data != 0 ? LD_YES : LD_NO;
}

ld_firmware_type QueryFirmware() {
    return ld_firmware_get_type();
}

ld_tristate QuerySecureBoot() {
    // Reading the SecureBoot firmware variable needs a privilege only
    // administrators hold; Windows mirrors the state here for everyone.
    return ReadRegistryFlag(L"SYSTEM\\CurrentControlSet\\Control\\SecureBoot\\State",
                            L"UEFISecureBootEnabled");
}

ld_tristate QueryFastStartup() {
    return ReadRegistryFlag(L"SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power",
                            L"HiberbootEnabled");
}

// Maps the shell's System.Volume.BitLockerProtection values.
ld_bitlocker_state MapBitLockerProtection(LONG value) {
    switch (value) {
    case 1: // on
    case 6: // on, volume locked
        return LD_BITLOCKER_ON;
    case 2:
        return LD_BITLOCKER_OFF;
    case 3: // encrypting
    case 4: // decrypting
        return LD_BITLOCKER_CONVERTING;
    case 5:
        return LD_BITLOCKER_SUSPENDED;
    default:
        return LD_BITLOCKER_UNKNOWN;
    }
}

// The BitLocker WMI provider is administrator-only, so the state is read
// from the shell property that Explorer uses for the drive icon overlay.
ld_bitlocker_state QueryBitLocker(const std::wstring& drive) {
    const HRESULT init = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    const bool owns_com = SUCCEEDED(init);
    if (!owns_com && init != RPC_E_CHANGED_MODE) {
        return LD_BITLOCKER_UNKNOWN;
    }

    ld_bitlocker_state state = LD_BITLOCKER_UNKNOWN;
    const std::wstring root = drive + L"\\";
    IShellItem2* item = nullptr;
    if (SUCCEEDED(SHCreateItemFromParsingName(root.c_str(), nullptr, IID_PPV_ARGS(&item)))) {
        PROPERTYKEY key = {};
        if (SUCCEEDED(PSGetPropertyKeyFromName(L"System.Volume.BitLockerProtection", &key))) {
            PROPVARIANT value;
            PropVariantInit(&value);
            if (SUCCEEDED(item->GetProperty(key, &value))) {
                if (value.vt == VT_I4) {
                    state = MapBitLockerProtection(value.lVal);
                }
                PropVariantClear(&value);
            }
        }
        item->Release();
    }

    if (owns_com) {
        CoUninitialize();
    }
    return state;
}

void QueryVolumeSpace(const std::wstring& drive, ld_preflight_report* report) {
    const std::wstring root = drive + L"\\";
    ULARGE_INTEGER free_to_caller = {};
    ULARGE_INTEGER total = {};
    ULARGE_INTEGER total_free = {};
    if (GetDiskFreeSpaceExW(root.c_str(), &free_to_caller, &total, &total_free)) {
        report->system_volume_total_bytes = total.QuadPart;
        report->system_volume_free_bytes = total_free.QuadPart;
    }
}

// Finds the physical disk number backing `drive`.
bool QueryDiskNumber(const std::wstring& drive, DWORD* disk_number) {
    const FileHandle volume = OpenDeviceForQuery(L"\\\\.\\" + drive);
    if (!volume.valid()) {
        return false;
    }

    VOLUME_DISK_EXTENTS extents = {};
    DWORD returned = 0;
    const BOOL ok = DeviceIoControl(volume.get(), IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, nullptr, 0,
                                    &extents, sizeof(extents), &returned, nullptr);
    // A volume spanning several disks reports ERROR_MORE_DATA but still
    // fills in the first extent, which is all that is needed here.
    if (!ok && GetLastError() != ERROR_MORE_DATA) {
        return false;
    }
    if (extents.NumberOfDiskExtents == 0) {
        return false;
    }

    *disk_number = extents.Extents[0].DiskNumber;
    return true;
}

void QuerySystemDisk(const std::wstring& drive, ld_preflight_report* report) {
    DWORD disk_number = 0;
    if (!QueryDiskNumber(drive, &disk_number)) {
        return;
    }

    const FileHandle disk =
        OpenDeviceForQuery(L"\\\\.\\PhysicalDrive" + std::to_wstring(disk_number));
    if (!disk.valid()) {
        return;
    }

    // GPT allows 128 partitions; size the buffer for all of them.
    constexpr size_t kMaxPartitions = 128;
    std::vector<BYTE> buffer(sizeof(DRIVE_LAYOUT_INFORMATION_EX) +
                             kMaxPartitions * sizeof(PARTITION_INFORMATION_EX));
    DWORD returned = 0;
    if (!DeviceIoControl(disk.get(), IOCTL_DISK_GET_DRIVE_LAYOUT_EX, nullptr, 0, buffer.data(),
                         static_cast<DWORD>(buffer.size()), &returned, nullptr)) {
        return;
    }

    const auto* layout = reinterpret_cast<const DRIVE_LAYOUT_INFORMATION_EX*>(buffer.data());
    switch (layout->PartitionStyle) {
    case PARTITION_STYLE_GPT:
        report->system_disk_style = LD_PARTITION_STYLE_GPT;
        break;
    case PARTITION_STYLE_MBR:
        report->system_disk_style = LD_PARTITION_STYLE_MBR;
        return;
    default:
        return;
    }

    for (DWORD i = 0; i < layout->PartitionCount; ++i) {
        const PARTITION_INFORMATION_EX& partition = layout->PartitionEntry[i];
        if (IsEqualGUID(partition.Gpt.PartitionType, kEspPartitionType)) {
            report->esp_size_bytes = static_cast<uint64_t>(partition.PartitionLength.QuadPart);
            break;
        }
    }
}

void QueryPower(ld_preflight_report* report) {
    SYSTEM_POWER_STATUS status = {};
    if (!GetSystemPowerStatus(&status)) {
        return;
    }

    if (status.ACLineStatus == 0) {
        report->on_ac_power = LD_NO;
    } else if (status.ACLineStatus == 1) {
        report->on_ac_power = LD_YES;
    }

    constexpr BYTE kNoSystemBattery = 128;
    constexpr BYTE kPercentUnknown = 255;
    if ((status.BatteryFlag & kNoSystemBattery) == 0 && status.BatteryLifePercent != kPercentUnknown) {
        report->battery_percent = status.BatteryLifePercent;
    }
}

} // namespace

ld_status __cdecl ld_preflight_run(ld_preflight_report* report) {
    if (report == nullptr || report->struct_size != sizeof(ld_preflight_report)) {
        return LD_ERROR_INVALID_ARGUMENT;
    }

    try {
        *report = {};
        report->struct_size = sizeof(ld_preflight_report);
        report->battery_percent = -1;

        const std::wstring drive = SystemDrive();
        report->firmware = QueryFirmware();
        report->secure_boot = QuerySecureBoot();
        report->fast_startup = QueryFastStartup();
        report->bitlocker = QueryBitLocker(drive);
        QueryVolumeSpace(drive, report);
        QuerySystemDisk(drive, report);
        QueryPower(report);
        return LD_OK;
    } catch (...) {
        return LD_ERROR_INTERNAL;
    }
}
