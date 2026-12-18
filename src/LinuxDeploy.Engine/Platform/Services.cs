using System;
using System.Collections.Generic;
using System.Linq;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>GPT partition type identifiers used by the installer.</summary>
    public static class PartitionTypes
    {
        public static readonly Guid EfiSystem = new Guid("c12a7328-f81f-11d2-ba4b-00a0c93ec93b");
        public static readonly Guid BasicData = new Guid("ebd0a0a2-b9e5-4433-87c0-68b6b72699c7");
        public static readonly Guid LinuxFileSystem = new Guid("0fc63daf-8483-4772-8e79-3d69d8477de4");
    }

    public sealed class PartitionInfo
    {
        public int Number { get; set; }

        public long Offset { get; set; }

        public long Size { get; set; }

        public Guid Type { get; set; }

        /// <summary>Unique partition identifier from the partition table.</summary>
        public Guid Id { get; set; }

        /// <summary>Drive letter, or '\0' when the partition has none.</summary>
        public char DriveLetter { get; set; }

        public long End => Offset + Size;

        public PartitionInfo Clone() => (PartitionInfo)MemberwiseClone();
    }

    /// <summary>Partition table of the disk that holds Windows.</summary>
    public sealed class DiskLayout
    {
        public int DiskNumber { get; set; }

        public long Size { get; set; }

        public int SectorSize { get; set; } = 512;

        public char WindowsDriveLetter { get; set; } = 'C';

        public List<PartitionInfo> Partitions { get; } = new List<PartitionInfo>();

        public PartitionInfo Windows => Partitions.FirstOrDefault(
            partition => char.ToUpperInvariant(partition.DriveLetter) == char.ToUpperInvariant(WindowsDriveLetter));

        public PartitionInfo EfiSystem => Partitions.FirstOrDefault(
            partition => partition.Type == PartitionTypes.EfiSystem);

        public PartitionInfo Find(Guid id) => Partitions.FirstOrDefault(partition => partition.Id == id);

        /// <summary>
        /// Where the space directly behind <paramref name="partition"/> ends:
        /// the start of the next partition, or the end of the usable area.
        /// </summary>
        public long FreeEndAfter(PartitionInfo partition)
        {
            // The backup partition table occupies the last 33 sectors; one
            // mebibyte is kept clear to stay aligned.
            long end = Size - (1L << 20);
            foreach (PartitionInfo other in Partitions)
            {
                if (other.Offset >= partition.End && other.Offset < end)
                {
                    end = other.Offset;
                }
            }

            // A partition that already reaches into that last mebibyte has
            // nothing behind it.
            return Math.Max(end, partition.End);
        }

        public DiskLayout Clone()
        {
            var copy = new DiskLayout
            {
                DiskNumber = DiskNumber,
                Size = Size,
                SectorSize = SectorSize,
                WindowsDriveLetter = WindowsDriveLetter,
            };
            copy.Partitions.AddRange(Partitions.Select(partition => partition.Clone()));
            return copy;
        }
    }

    /// <summary>
    /// Changes to the system disk. Implementations address partitions by
    /// their unique identifier and re-read the disk before every change.
    /// </summary>
    public interface IStorageService
    {
        DiskLayout ReadLayout();

        /// <summary>Smallest size Windows allows its own partition to shrink to.</summary>
        long GetMinimumWindowsSize();

        /// <summary>Largest size the Windows partition can grow to in place.</summary>
        long GetMaximumWindowsSize();

        void ResizeWindows(long newSize);

        /// <summary>Creates an unformatted partition without a drive letter.</summary>
        PartitionInfo CreatePartition(long offset, long size, Guid type);

        void FormatFat32(Guid partition, string label);

        /// <summary>Makes the partition reachable through a folder and returns its path.</summary>
        string Mount(Guid partition);

        void Unmount(Guid partition);

        void DeletePartition(Guid partition);
    }

    /// <summary>UEFI boot variables.</summary>
    public interface IFirmwareService
    {
        /// <summary>Creates a boot option that is not part of the boot order and returns its number.</summary>
        int CreateBootEntry(string description, DiskLayout disk, PartitionInfo partition, string loaderPath);

        void DeleteBootEntry(int number);

        /// <summary>Selects the option for the next start only.</summary>
        void SetBootNext(int number);

        void ClearBootNext();

        /// <summary>
        /// Deletes every boot option that starts from the partition and takes
        /// it out of the boot order. Returns how many were removed.
        /// </summary>
        int DeleteBootEntriesFor(Guid partition);
    }

    public sealed class PowerState
    {
        /// <summary>True on mains power, false on battery, null when unknown.</summary>
        public bool? OnMains { get; set; }

        /// <summary>0 to 100, or -1 without a battery.</summary>
        public int BatteryPercent { get; set; } = -1;
    }

    /// <summary>A Wi-Fi network the computer is connected to.</summary>
    public sealed class WifiNetwork
    {
        public string Name { get; set; }

        /// <summary>Network key, or null for an open network or when it was not asked for.</summary>
        public string Key { get; set; }

        /// <summary>True when the network only accepts WPA3 personal (SAE).</summary>
        public bool UsesSae { get; set; }

        /// <summary>True for networks the installer cannot join with a name and key alone.</summary>
        public bool Unsupported { get; set; }
    }

    /// <summary>Windows settings and state outside the disk.</summary>
    public interface ISystemSettings
    {
        /// <summary>Null when the setting cannot be read.</summary>
        bool? FastStartup { get; }

        void SetFastStartup(bool enabled);

        PowerState ReadPower();

        /// <summary>The connected Wi-Fi network, or null. The key needs elevation.</summary>
        WifiNetwork ReadWifi(bool withKey);

        void Restart();
    }
}
