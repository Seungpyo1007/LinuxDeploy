// Public C ABI of the LinuxDeploy native core.
//
// Everything exported here must stay callable through P/Invoke: plain C
// types only, no exceptions crossing the boundary.
#pragma once

#include <stdint.h>

#ifdef LINUXDEPLOY_CORE_EXPORTS
#define LD_API __declspec(dllexport)
#else
#define LD_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C" {
#endif

// Result of a core operation.
typedef enum ld_status {
    LD_OK = 0,
    LD_ERROR_INVALID_ARGUMENT = 1,
    LD_ERROR_INTERNAL = 2,
    // The process lacks a privilege the operation needs; it is not elevated.
    LD_ERROR_ACCESS_DENIED = 3,
    LD_ERROR_BUFFER_TOO_SMALL = 4,
} ld_status;

// A yes/no answer that may be impossible to determine.
typedef enum ld_tristate {
    LD_UNKNOWN = 0,
    LD_NO = 1,
    LD_YES = 2,
} ld_tristate;

// Firmware interface the running system was booted with.
typedef enum ld_firmware_type {
    LD_FIRMWARE_UNKNOWN = 0,
    LD_FIRMWARE_BIOS = 1,
    LD_FIRMWARE_UEFI = 2,
} ld_firmware_type;

// Returns the core library version as a static, null-terminated UTF-16
// string. The caller must not free it.
LD_API const wchar_t* __cdecl ld_core_version(void);

// Detects how the running Windows installation was booted.
LD_API ld_firmware_type __cdecl ld_firmware_get_type(void);

#ifdef __cplusplus
}
#endif
