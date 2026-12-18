#include "linuxdeploy/core.h"

#include <windows.h>

const wchar_t* __cdecl ld_core_version(void) {
    return L"0.3.0";
}

ld_firmware_type __cdecl ld_firmware_get_type(void) {
    FIRMWARE_TYPE type = FirmwareTypeUnknown;
    if (!GetFirmwareType(&type)) {
        return LD_FIRMWARE_UNKNOWN;
    }

    switch (type) {
    case FirmwareTypeBios:
        return LD_FIRMWARE_BIOS;
    case FirmwareTypeUefi:
        return LD_FIRMWARE_UEFI;
    default:
        return LD_FIRMWARE_UNKNOWN;
    }
}
