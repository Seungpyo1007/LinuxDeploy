using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>
    /// Reads a partition's place in the partition table from the disk itself.
    /// The firmware names a partition by that place, and the number Windows
    /// reports is something else: right after Windows creates a partition it
    /// numbers it after all the others, while the table on the disk is kept
    /// in the order the partitions lie in. A boot option made with the Windows
    /// number points at nothing.
    /// </summary>
    public static class GptTable
    {
        private const int HeaderEntriesStart = 72;
        private const int HeaderEntryCount = 80;
        private const int HeaderEntrySize = 84;
        private const int EntryIdOffset = 16;

        // More than any table has; a damaged header must not make this read forever.
        private const int MostEntries = 1024;

        /// <summary>Number of the partition, counted from 1 over every place in the table, empty ones included.</summary>
        public static int FindNumber(Stream disk, int sectorSize, Guid partition)
        {
            if (sectorSize < 512 || partition == Guid.Empty)
            {
                throw new ArgumentException("A sector size and a partition are needed.");
            }

            byte[] header = Read(disk, sectorSize, sectorSize);
            if (BitConverter.ToUInt64(header, 0) != 0x5452415020494645UL)
            {
                throw new InvalidDataException("The disk has no GUID partition table.");
            }

            long start = (long)BitConverter.ToUInt64(header, HeaderEntriesStart);
            long count = BitConverter.ToUInt32(header, HeaderEntryCount);
            int size = (int)BitConverter.ToUInt32(header, HeaderEntrySize);
            if (start < 2 || count < 1 || count > MostEntries || size < 128 || size > sectorSize)
            {
                throw new InvalidDataException("The partition table header is not valid.");
            }

            // The disk is only read in whole sectors.
            int length = (int)((count * size + sectorSize - 1) / sectorSize * sectorSize);
            byte[] entries = Read(disk, start * sectorSize, length);
            var id = new byte[16];
            for (int index = 0; index < count; index++)
            {
                Buffer.BlockCopy(entries, index * size + EntryIdOffset, id, 0, id.Length);
                if (new Guid(id) == partition)
                {
                    return index + 1;
                }
            }

            throw new InvalidDataException("The partition is not in the partition table.");
        }

        /// <summary>The same for a disk of this computer; needs an elevated process.</summary>
        public static int FindNumber(int diskNumber, int sectorSize, Guid partition)
        {
            string path = @"\\.\PhysicalDrive" + diskNumber.ToString(CultureInfo.InvariantCulture);
            SafeFileHandle handle = CreateFile(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Disk " + diskNumber + " could not be opened for reading.");
            }

            // A buffer of one byte: every read goes to the disk as asked for.
            using (var disk = new FileStream(handle, FileAccess.Read, 1))
            {
                return FindNumber(disk, sectorSize, partition);
            }
        }

        private static byte[] Read(Stream disk, long offset, int length)
        {
            var data = new byte[length];
            disk.Seek(offset, SeekOrigin.Begin);
            int done = 0;
            while (done < length)
            {
                int read = disk.Read(data, done, length - done);
                if (read <= 0)
                {
                    throw new EndOfStreamException("The disk ended inside the partition table.");
                }

                done += read;
            }

            return data;
        }

        private const uint GenericRead = 0x80000000;
        private const uint ShareReadWrite = 3;
        private const uint OpenExisting = 3;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);
    }
}
