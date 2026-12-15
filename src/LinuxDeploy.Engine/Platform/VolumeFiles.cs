using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>
    /// Moves files inside a mounted NTFS volume with the interface Windows'
    /// own defragmenter uses (FSCTL_MOVE_FILE). The file system does the
    /// moving: it copies the data, switches the file over and refuses what
    /// is not safe. Nothing is written to the volume directly.
    /// </summary>
    public static class VolumeFiles
    {
        /// <summary>A run of clusters of a file: where it is in the file and on the volume.</summary>
        public struct Extent
        {
            public long Vcn;
            public long Lcn;
            public long Length;
        }

        private const int MostExtents = 100000;
        private const int MostRefusals = 50;

        /// <summary>
        /// True for files of NTFS itself, such as "\$Mft::$BITMAP". Files that
        /// are deleted but still open are listed among them and cannot be moved.
        /// </summary>
        public static bool IsFileSystemFile(string file)
        {
            return file != null
                && file.StartsWith(@"\$", StringComparison.Ordinal)
                && !file.StartsWith(@"\$Extend\$Deleted\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Moves every part of the file that is not between the two byte
        /// positions to free space between them. Needs an elevated process.
        /// </summary>
        /// <returns>The number of clusters moved.</returns>
        public static long MoveBetween(char driveLetter, string file, long lowBytes, long highBytes, Action<string> log)
        {
            string root = driveLetter + ":";
            if (!GetDiskFreeSpace(root + "\\", out uint sectors, out uint bytes, out _, out _))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            long cluster = (long)sectors * bytes;
            long low = (lowBytes + cluster - 1) / cluster;
            long high = highBytes / cluster;

            using (SafeFileHandle volume = Open(@"\\.\" + root, GenericRead | GenericWrite, 0))
            using (SafeFileHandle handle = Open(root + file, ReadAttributes | Synchronize, BackupSemantics | OpenReparsePoint))
            {
                long moved = 0;
                foreach (Extent extent in ReadExtents(handle))
                {
                    if (extent.Lcn < 0 || (extent.Lcn >= low && extent.Lcn + extent.Length <= high))
                    {
                        continue;
                    }

                    MoveExtent(volume, handle, extent, low, high);
                    moved += extent.Length;
                }

                log(string.Format(CultureInfo.InvariantCulture, "moved {0} clusters of {1}", moved, file));
                return moved;
            }
        }

        /// <summary>
        /// The first free run of the wanted length, or the longest one when
        /// none is that long. A set bit is a cluster in use.
        /// </summary>
        public static bool FindFree(byte[] bitmap, long count, long from, long wanted, out long start, out long length)
        {
            start = -1;
            length = 0;
            long runStart = -1;
            for (long index = from; index <= count; index++)
            {
                bool free = index < count && (bitmap[index >> 3] & (1 << (int)(index & 7))) == 0;
                if (free)
                {
                    if (runStart < 0)
                    {
                        runStart = index;
                    }

                    if (index - runStart + 1 >= wanted)
                    {
                        start = runStart;
                        length = wanted;
                        return true;
                    }
                }
                else if (runStart >= 0)
                {
                    if (index - runStart > length)
                    {
                        start = runStart;
                        length = index - runStart;
                    }

                    runStart = -1;
                }
            }

            return start >= 0;
        }

        private static void MoveExtent(SafeFileHandle volume, SafeFileHandle file, Extent extent, long low, long high)
        {
            // The map is out of date the moment it is read: other programs
            // go on writing. A refused target is skipped for the next one.
            byte[] bitmap = ReadBitmap(volume, low, high, out long first, out long count);
            long done = 0;
            long from = low - first;
            int refusals = 0;
            while (done < extent.Length)
            {
                if (!FindFree(bitmap, count, from, extent.Length - done, out long start, out long length))
                {
                    throw new IOException("There is no free space to move the file to.");
                }

                var move = new MoveFileData
                {
                    File = file.DangerousGetHandle(),
                    StartingVcn = extent.Vcn + done,
                    StartingLcn = first + start,
                    ClusterCount = (uint)Math.Min(length, 1 << 20),
                };
                int error = 0;
                if (!DeviceIoControl(volume, MoveFile, ref move, Marshal.SizeOf(typeof(MoveFileData)),
                    IntPtr.Zero, 0, out _, IntPtr.Zero))
                {
                    error = Marshal.GetLastWin32Error();
                }

                if (error == 0)
                {
                    done += move.ClusterCount;
                }
                else if (++refusals > MostRefusals)
                {
                    throw new Win32Exception(error);
                }

                for (long index = start; index < start + move.ClusterCount; index++)
                {
                    bitmap[index >> 3] |= (byte)(1 << (int)(index & 7));
                }
            }
        }

        private static IList<Extent> ReadExtents(SafeFileHandle file)
        {
            var extents = new List<Extent>();
            var answer = new byte[64 * 1024];
            long vcn = 0;
            while (true)
            {
                bool complete = DeviceIoControl(file, GetRetrievalPointers, ref vcn, sizeof(long),
                    answer, answer.Length, out _, IntPtr.Zero);
                int error = complete ? 0 : Marshal.GetLastWin32Error();
                if (error == EndOfFile)
                {
                    // Small enough to live inside the file table.
                    return extents;
                }

                if (error != 0 && error != MoreData)
                {
                    throw new Win32Exception(error);
                }

                int number = BitConverter.ToInt32(answer, 0);
                long start = BitConverter.ToInt64(answer, 8);
                for (int index = 0; index < number; index++)
                {
                    long next = BitConverter.ToInt64(answer, 16 + index * 16);
                    extents.Add(new Extent { Vcn = start, Lcn = BitConverter.ToInt64(answer, 24 + index * 16), Length = next - start });
                    start = next;
                }

                if (complete)
                {
                    return extents;
                }

                if (number == 0 || extents.Count > MostExtents)
                {
                    throw new IOException("The file is in too many pieces.");
                }

                vcn = start;
            }
        }

        // Windows may begin a little before the cluster asked for.
        private static byte[] ReadBitmap(SafeFileHandle volume, long low, long high, out long first, out long count)
        {
            var answer = new byte[16 + (high - low) / 8 + 16];
            long start = low;
            if (!DeviceIoControl(volume, GetVolumeBitmap, ref start, sizeof(long), answer, answer.Length, out int returned, IntPtr.Zero)
                && Marshal.GetLastWin32Error() != MoreData)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            first = BitConverter.ToInt64(answer, 0);
            count = Math.Min(high - first, Math.Min(BitConverter.ToInt64(answer, 8), (returned - 16L) * 8));
            var bitmap = new byte[answer.Length - 16];
            Buffer.BlockCopy(answer, 16, bitmap, 0, bitmap.Length);
            return bitmap;
        }

        private static SafeFileHandle Open(string path, uint access, uint flags)
        {
            SafeFileHandle handle = CreateFile(path, access, ShareAll, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, path + " could not be opened: " + new Win32Exception(error).Message);
            }

            return handle;
        }

        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint ReadAttributes = 0x80;
        private const uint Synchronize = 0x100000;
        private const uint ShareAll = 7;
        private const uint OpenExisting = 3;
        private const uint BackupSemantics = 0x02000000;
        private const uint OpenReparsePoint = 0x00200000;
        private const uint GetVolumeBitmap = 0x0009006F;
        private const uint GetRetrievalPointers = 0x00090073;
        private const uint MoveFile = 0x00090074;
        private const int EndOfFile = 38;
        private const int MoreData = 234;

        [StructLayout(LayoutKind.Sequential)]
        private struct MoveFileData
        {
            public IntPtr File;
            public long StartingVcn;
            public long StartingLcn;
            public uint ClusterCount;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetDiskFreeSpace(string root, out uint sectorsPerCluster, out uint bytesPerSector,
            out uint freeClusters, out uint totalClusters);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref long input, int inputSize,
            [Out] byte[] output, int outputSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref MoveFileData input, int inputSize,
            IntPtr output, int outputSize, out int returned, IntPtr overlapped);
    }
}