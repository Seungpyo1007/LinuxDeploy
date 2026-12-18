using System;
using System.Globalization;
using System.IO;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>
    /// Storage service that changes a copy of the disk layout in memory and
    /// logs what the real one would do. Reads start from the real layout, so
    /// the same checks run as in a real installation.
    /// </summary>
    public sealed class DryRunStorage : IStorageService
    {
        private readonly Action<string> _log;
        private readonly long _minimumWindowsSize;
        private readonly string _mountFolder;
        private readonly DiskLayout _layout;

        public DryRunStorage(DiskLayout current, long minimumWindowsSize, string mountFolder, Action<string> log)
        {
            _layout = current.Clone();
            _minimumWindowsSize = minimumWindowsSize;
            _mountFolder = mountFolder;
            _log = log;
        }

        public DiskLayout ReadLayout() => _layout.Clone();

        public long GetMinimumWindowsSize() => _minimumWindowsSize;

        public long GetMaximumWindowsSize()
        {
            PartitionInfo windows = _layout.Windows;
            return _layout.FreeEndAfter(windows) - windows.Offset;
        }

        public void ResizeWindows(long newSize)
        {
            PartitionInfo windows = _layout.Windows;
            _log(string.Format(CultureInfo.InvariantCulture,
                "would resize partition {0} ({1}:) from {2} to {3} bytes",
                windows.Number, windows.DriveLetter, windows.Size, newSize));
            windows.Size = newSize;
        }

        public PartitionInfo CreatePartition(long offset, long size, Guid type)
        {
            foreach (PartitionInfo other in _layout.Partitions)
            {
                if (offset < other.End && other.Offset < offset + size)
                {
                    throw new InvalidOperationException("The new partition would overlap partition " + other.Number + ".");
                }
            }

            int number = 1;
            foreach (PartitionInfo other in _layout.Partitions)
            {
                number = Math.Max(number, other.Number + 1);
            }

            var created = new PartitionInfo
            {
                Number = number,
                Offset = offset,
                Size = size,
                Type = type,
                Id = Guid.NewGuid(),
            };
            _layout.Partitions.Add(created);
            _log(string.Format(CultureInfo.InvariantCulture,
                "would create partition {0} at offset {1}, {2} bytes, type {3} (placeholder id {4})",
                number, offset, size, type, created.Id));
            return created.Clone();
        }

        public void FormatFat32(Guid partition, string label)
        {
            _log("would format partition " + Require(partition).Number + " as FAT32, label " + label);
        }

        public string Mount(Guid partition)
        {
            _log("would mount partition " + Require(partition).Number + "; files go to " + _mountFolder + " instead");
            Directory.CreateDirectory(_mountFolder);
            return _mountFolder;
        }

        public void Unmount(Guid partition)
        {
            _log("would unmount partition " + Require(partition).Number);
        }

        public void DeletePartition(Guid partition)
        {
            PartitionInfo target = Require(partition);
            _log("would delete partition " + target.Number);
            _layout.Partitions.Remove(target);
        }

        private PartitionInfo Require(Guid partition)
        {
            return _layout.Find(partition)
                ?? throw new InvalidOperationException("Partition " + partition + " is not on the system disk.");
        }
    }

    /// <summary>Firmware service that only logs.</summary>
    public sealed class DryRunFirmware : IFirmwareService
    {
        // Far above the numbers firmware hands out, so a dry-run journal can
        // never be mistaken for a real one.
        private const int PlaceholderNumber = 0xFFFE;

        private readonly Action<string> _log;

        public DryRunFirmware(Action<string> log)
        {
            _log = log;
        }

        public int CreateBootEntry(string description, DiskLayout disk, PartitionInfo partition, string loaderPath)
        {
            _log(string.Format(CultureInfo.InvariantCulture,
                "would create boot option \"{0}\": partition {1} ({2}), start sector {3}, {4} sectors, loader {5}",
                description, partition.Number, partition.Id, partition.Offset / disk.SectorSize,
                partition.Size / disk.SectorSize, loaderPath));
            return PlaceholderNumber;
        }

        public void DeleteBootEntry(int number)
        {
            _log("would delete boot option " + number.ToString("X4", CultureInfo.InvariantCulture));
        }

        public void SetBootNext(int number)
        {
            _log("would set BootNext to " + number.ToString("X4", CultureInfo.InvariantCulture)
                + "; the boot order stays as it is");
        }

        public void ClearBootNext()
        {
            _log("would clear BootNext");
        }

        public int DeleteBootEntriesFor(Guid partition)
        {
            _log("would delete boot options that start from partition " + partition);
            return 0;
        }
    }

    /// <summary>Reads real settings but logs instead of changing them.</summary>
    public sealed class DryRunSettings : ISystemSettings
    {
        private readonly ISystemSettings _real;
        private readonly Action<string> _log;

        public DryRunSettings(ISystemSettings real, Action<string> log)
        {
            _real = real;
            _log = log;
        }

        public bool? FastStartup => _real.FastStartup;

        public void SetFastStartup(bool enabled)
        {
            _log("would turn Fast Startup " + (enabled ? "on" : "off"));
        }

        public PowerState ReadPower() => _real.ReadPower();

        public WifiNetwork ReadWifi(bool withKey)
        {
            // The key is never read in a dry run.
            WifiNetwork network = _real.ReadWifi(false);
            if (network != null && withKey)
            {
                _log("would read the key of Wi-Fi network \"" + network.Name + "\"");
            }

            return network;
        }

        public void Restart()
        {
            _log("would restart the computer");
        }
    }
}
