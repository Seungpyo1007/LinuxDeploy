// UEFI boot variables.
//
// Only ld_boot_option_build works without elevation; every other function
// reads or writes firmware variables and needs an elevated process.
#pragma once

#include "linuxdeploy/core.h"

#ifdef __cplusplus
extern "C" {
#endif

// A partition as a boot option names it.
typedef struct ld_boot_target {
    // Must be set to sizeof(ld_boot_target) by the caller.
    uint32_t struct_size;
    // Number of the partition in the partition table, starting at 1.
    uint32_t partition_number;
    // Start and length of the partition in logical sectors.
    uint64_t start_lba;
    uint64_t size_lba;
    // Unique partition identifier, in the byte order of a GUID structure.
    uint8_t partition_guid[16];
} ld_boot_target;

// Builds the bytes of a boot option that starts `loader_path` (for example
// L"\\EFI\\BOOT\\BOOTx64.EFI") from the partition. Writes nothing but
// `buffer`. `size` receives the number of bytes; when `capacity` is too
// small the call fails with LD_ERROR_BUFFER_TOO_SMALL and `size` holds the
// capacity that is needed.
LD_API ld_status __cdecl ld_boot_option_build(const wchar_t* description,
                                             const ld_boot_target* target,
                                             const wchar_t* loader_path,
                                             uint8_t* buffer,
                                             uint32_t capacity,
                                             uint32_t* size);

// Stores a new boot option under the first unused Boot#### variable and
// returns its number. The boot order is not changed, so the option is
// only ever started through ld_boot_next_set.
LD_API ld_status __cdecl ld_boot_entry_create(const wchar_t* description,
                                             const ld_boot_target* target,
                                             const wchar_t* loader_path,
                                             uint16_t* number);

// Deletes one boot option and takes it out of the boot order. Deleting an
// option that does not exist succeeds.
LD_API ld_status __cdecl ld_boot_entry_delete(uint16_t number);

// Makes the firmware start the option once, on the next start only.
LD_API ld_status __cdecl ld_boot_next_set(uint16_t number);

// Removes a pending one-time selection, if there is one.
LD_API ld_status __cdecl ld_boot_next_clear(void);

// Deletes every boot option that starts from the partition with this
// identifier and takes them out of the boot order. `removed` receives how
// many were deleted. An identifier of all zero bytes is rejected.
LD_API ld_status __cdecl ld_boot_entries_delete_for_partition(const uint8_t* partition_guid,
                                                             uint32_t* removed);

#ifdef __cplusplus
}
#endif
