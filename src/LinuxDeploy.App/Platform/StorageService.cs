using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using LinuxDeploy.App.Install;

namespace LinuxDeploy.App.Platform
{
    /// <summary>
    /// The system disk through the Windows Storage Management classes, the
    /// same interface Disk Management uses. Reading works for every user;
    /// every change needs an elevated process.
    /// </summary>
    public sealed class StorageService : IStorageService
    {
        private const string Namespace = @"\\.\root\Microsoft\Windows\Storage";

        private readonly ManagementScope _scope = new ManagementScope(Namespace);
        private readonly char _windowsLetter;

        public StorageService()
        {
            _windowsLetter = char.ToUpperInvariant(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows)[0]);
        }

        public DiskLayout ReadLayout()
        {
            uint? diskNumber = null;
            foreach (ManagementObject partition in Query("SELECT * FROM MSFT_Partition"))
            {
                if (LetterOf(partition) == _windowsLetter)
                {
                    diskNumber = (uint)partition["DiskNumber"];
                }
            }

            if (diskNumber == null)
            {
                throw new InvalidOperationException("The Windows partition was not found.");
            }

            var layout = new DiskLayout { DiskNumber = (int)diskNumber.Value, WindowsDriveLetter = _windowsLetter };
            using (ManagementObject disk = FindDisk(diskNumber.Value))
            {
                layout.Size = (long)(ulong)disk["Size"];
                layout.SectorSize = (int)(uint)disk["LogicalSectorSize"];
            }

            foreach (ManagementObject partition in Query(
                "SELECT * FROM MSFT_Partition WHERE DiskNumber = " + diskNumber.Value.ToString(CultureInfo.InvariantCulture)))
            {
                layout.Partitions.Add(new PartitionInfo
                {
                    Number = (int)(uint)partition["PartitionNumber"],
                    Offset = (long)(ulong)partition["Offset"],
                    Size = (long)(ulong)partition["Size"],
                    Type = ParseGuid(partition["GptType"] as string),
                    Id = ParseGuid(partition["Guid"] as string),
                    DriveLetter = LetterOf(partition),
                });
            }

            layout.Partitions.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            return layout;
        }

        public long GetMinimumWindowsSize() => SupportedSize("SizeMin");

        public long GetMaximumWindowsSize() => SupportedSize("SizeMax");

        public void ResizeWindows(long newSize)
        {
            using (ManagementObject windows = FindPartition(ReadLayout().Windows.Id))
            using (ManagementBaseObject parameters = windows.GetMethodParameters("Resize"))
            {
                parameters["Size"] = (ulong)newSize;
                Invoke(windows, "Resize", parameters).Dispose();
            }
        }

        public PartitionInfo CreatePartition(long offset, long size, Guid type)
        {
            DiskLayout before = ReadLayout();
            foreach (PartitionInfo other in before.Partitions)
            {
                if (offset < other.End && other.Offset < offset + size)
                {
                    throw new InvalidOperationException("The new partition would overlap partition " + other.Number + ".");
                }
            }

            Guid created;
            using (ManagementObject disk = FindDisk((uint)before.DiskNumber))
            using (ManagementBaseObject parameters = disk.GetMethodParameters("CreatePartition"))
            {
                parameters["Size"] = (ulong)size;
                parameters["Offset"] = (ulong)offset;
                parameters["GptType"] = type.ToString("B");
                parameters["AssignDriveLetter"] = false;
                using (ManagementBaseObject result = Invoke(disk, "CreatePartition", parameters))
                {
                    var partition = (ManagementBaseObject)result["CreatedPartition"];
                    created = ParseGuid(partition["Guid"] as string);
                }
            }

            // Windows would otherwise give the partition a drive letter at the next start.
            using (ManagementObject partition = FindPartition(created))
            using (ManagementBaseObject parameters = partition.GetMethodParameters("SetAttributes"))
            {
                parameters["NoDefaultDriveLetter"] = true;
                Invoke(partition, "SetAttributes", parameters).Dispose();
            }

            PartitionInfo info = ReadLayout().Find(created);
            if (info == null || info.Offset != offset)
            {
                throw new InvalidOperationException("The new partition is not where it was asked for.");
            }

            return info;
        }

        public void FormatFat32(Guid partition, string label)
        {
            using (ManagementObject target = FindPartition(partition))
            {
                RefuseWindowsPartitions(target);
                using (ManagementObjectCollection volumes = target.GetRelated("MSFT_Volume"))
                {
                    foreach (ManagementObject volume in volumes)
                    {
                        using (volume)
                        using (ManagementBaseObject parameters = volume.GetMethodParameters("Format"))
                        {
                            parameters["FileSystem"] = "FAT32";
                            parameters["FileSystemLabel"] = label;
                            parameters["Full"] = false;
                            parameters["Force"] = true;
                            Invoke(volume, "Format", parameters).Dispose();
                            return;
                        }
                    }
                }
            }

            throw new InvalidOperationException("The partition has no volume to format.");
        }

        public string Mount(Guid partition)
        {
            string folder = MountFolder(partition);
            Directory.CreateDirectory(folder);
            using (ManagementObject target = FindPartition(partition))
            using (ManagementBaseObject parameters = target.GetMethodParameters("AddAccessPath"))
            {
                parameters["AccessPath"] = folder;
                parameters["AssignDriveLetter"] = false;
                Invoke(target, "AddAccessPath", parameters).Dispose();
            }

            return folder;
        }

        public void Unmount(Guid partition)
        {
            string folder = MountFolder(partition);
            using (ManagementObject target = FindPartition(partition))
            using (ManagementBaseObject parameters = target.GetMethodParameters("RemoveAccessPath"))
            {
                parameters["AccessPath"] = folder;
                Invoke(target, "RemoveAccessPath", parameters).Dispose();
            }

            // Not recursive: the folder is only removed once it is an empty
            // folder again and no longer a way into the partition.
            Directory.Delete(folder, false);
        }

        public void DeletePartition(Guid partition)
        {
            using (ManagementObject target = FindPartition(partition))
            {
                RefuseWindowsPartitions(target);
                Invoke(target, "DeleteObject", null).Dispose();
            }
        }

        private static string MountFolder(Guid partition)
        {
            return Path.Combine(AppPaths.Mounts, partition.ToString("N"));
        }

        // Last line of defence: whatever the caller asks, the partitions
        // Windows starts from and lives on are never formatted or deleted.
        private void RefuseWindowsPartitions(ManagementBaseObject partition)
        {
            bool isSystem = partition["IsSystem"] is bool system && system;
            bool isBoot = partition["IsBoot"] is bool boot && boot;
            if (isSystem || isBoot || LetterOf(partition) == _windowsLetter)
            {
                throw new InvalidOperationException("Refusing to change a partition that belongs to Windows.");
            }
        }

        private long SupportedSize(string property)
        {
            using (ManagementObject windows = FindPartition(ReadLayout().Windows.Id))
            using (ManagementBaseObject result = Invoke(windows, "GetSupportedSize", null))
            {
                return (long)(ulong)result[property];
            }
        }

        private List<ManagementObject> Query(string query)
        {
            var found = new List<ManagementObject>();
            using (var searcher = new ManagementObjectSearcher(_scope, new ObjectQuery(query)))
            using (ManagementObjectCollection results = searcher.Get())
            {
                foreach (ManagementObject result in results)
                {
                    found.Add(result);
                }
            }

            return found;
        }

        private ManagementObject FindDisk(uint number)
        {
            List<ManagementObject> disks = Query(
                "SELECT * FROM MSFT_Disk WHERE Number = " + number.ToString(CultureInfo.InvariantCulture));
            return disks.Count > 0 ? disks[0] : throw new InvalidOperationException("Disk " + number + " was not found.");
        }

        private ManagementObject FindPartition(Guid id)
        {
            ManagementObject found = null;
            foreach (ManagementObject partition in Query("SELECT * FROM MSFT_Partition"))
            {
                if (found == null && id != Guid.Empty && ParseGuid(partition["Guid"] as string) == id)
                {
                    found = partition;
                }
                else
                {
                    partition.Dispose();
                }
            }

            return found ?? throw new InvalidOperationException("Partition " + id + " was not found.");
        }

        private static ManagementBaseObject Invoke(ManagementObject target, string method, ManagementBaseObject parameters)
        {
            ManagementBaseObject result;
            try
            {
                result = target.InvokeMethod(method, parameters, null);
            }
            catch (ManagementException error)
            {
                throw new InvalidOperationException(method + " failed: " + error.Message, error);
            }

            uint code = Convert.ToUInt32(result["ReturnValue"], CultureInfo.InvariantCulture);
            if (code != 0)
            {
                result.Dispose();
                throw new InvalidOperationException(
                    method + " failed with code " + code.ToString(CultureInfo.InvariantCulture) + ".");
            }

            return result;
        }

        private static char LetterOf(ManagementBaseObject partition)
        {
            return partition["DriveLetter"] is char letter && letter != '\0' ? char.ToUpperInvariant(letter) : '\0';
        }

        private static Guid ParseGuid(string text)
        {
            return Guid.TryParse(text, out Guid value) ? value : Guid.Empty;
        }
    }
}
