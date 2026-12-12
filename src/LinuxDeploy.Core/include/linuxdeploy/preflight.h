// Read-only inspection of the machine before any change is made.
//
// Nothing in this header writes to disk, the registry or firmware, and
// nothing requires elevation.
#pragma once

#include "linuxdeploy/core.h"

#ifdef __cplusplus
extern "C" {
#endif

// BitLocker protection of the Windows system volume.
typedef enum ld_bitlocker_state {
    LD_BITLOCKER_UNKNOWN = 0,
    LD_BITLOCKER_OFF = 1,
    LD_BITLOCKER_ON = 2,
    LD_BITLOCKER_SUSPENDED = 3,
    // Encryption or decryption is in progress.
    LD_BITLOCKER_CONVERTING = 4,
} ld_bitlocker_state;

// Partition table format of the disk holding the Windows system volume.
typedef enum ld_partition_style {
    LD_PARTITION_STYLE_UNKNOWN = 0,
    LD_PARTITION_STYLE_MBR = 1,
    LD_PARTITION_STYLE_GPT = 2,
} ld_partition_style;

// Snapshot of everything the preflight stage looks at. Fields that could
// not be determined hold their UNKNOWN value, 0 for sizes, or -1 for
// battery_percent.
typedef struct ld_preflight_report {
    // Must be set to sizeof(ld_preflight_report) by the caller.
    uint32_t struct_size;
    int32_t firmware;          // ld_firmware_type
    int32_t secure_boot;       // ld_tristate
    int32_t bitlocker;         // ld_bitlocker_state
    int32_t fast_startup;      // ld_tristate
    int32_t system_disk_style; // ld_partition_style
    int32_t on_ac_power;       // ld_tristate
    int32_t battery_percent;   // 0-100, or -1 when there is no battery
    uint64_t system_volume_total_bytes;
    uint64_t system_volume_free_bytes;
    // Size of the EFI system partition on the system disk.
    uint64_t esp_size_bytes;
} ld_preflight_report;

// Fills `report`. Individual checks that fail leave their field unknown
// instead of failing the whole call.
LD_API ld_status __cdecl ld_preflight_run(ld_preflight_report* report);

#ifdef __cplusplus
}
#endif
