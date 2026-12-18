using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace LinuxDeploy.Engine.Payload
{
    /// <summary>A file inside an ISO 9660 image.</summary>
    public sealed class IsoFile
    {
        internal IsoFile(string path)
        {
            Path = path;
        }

        /// <summary>Path from the root of the image, with forward slashes.</summary>
        public string Path { get; }

        public long Size { get; internal set; }

        /// <summary>Byte ranges of the image that make up the file, in order.</summary>
        internal List<KeyValuePair<long, long>> Extents { get; } = new List<KeyValuePair<long, long>>();
    }

    /// <summary>
    /// Reads the files of an ISO 9660 image through its Joliet directory,
    /// which keeps the long names. Reading the image directly means it never
    /// has to be mounted, so the same code runs without elevation.
    /// </summary>
    public sealed class IsoReader : IDisposable
    {
        private const int SectorSize = 2048;
        private const int FirstDescriptor = 16;
        private const int MaximumDepth = 32;

        private readonly FileStream _stream;
        private readonly List<IsoFile> _files = new List<IsoFile>();

        public IsoReader(string path)
        {
            _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                byte[] root = FindJolietRoot();
                ReadDirectory(string.Empty, ReadUInt32(root, 2), ReadUInt32(root, 10), 0);
            }
            catch
            {
                _stream.Dispose();
                throw;
            }
        }

        public IReadOnlyList<IsoFile> Files => _files;

        /// <summary>Volume label of the image, without padding.</summary>
        public string VolumeLabel { get; private set; } = string.Empty;

        public IsoFile Find(string path)
        {
            return _files.Find(file => string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        public byte[] ReadAll(IsoFile file)
        {
            using (var buffer = new MemoryStream())
            {
                CopyTo(file, buffer, null, CancellationToken.None);
                return buffer.ToArray();
            }
        }

        /// <param name="progress">Receives the number of bytes copied by each step.</param>
        public void CopyTo(IsoFile file, Stream output, Action<int> progress, CancellationToken cancellation)
        {
            var buffer = new byte[1 << 20];
            foreach (KeyValuePair<long, long> extent in file.Extents)
            {
                _stream.Position = extent.Key;
                long left = extent.Value;
                while (left > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int read = _stream.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (read <= 0)
                    {
                        throw new InvalidDataException("The image ends inside " + file.Path + ".");
                    }

                    output.Write(buffer, 0, read);
                    left -= read;
                    progress?.Invoke(read);
                }
            }
        }

        public void Dispose()
        {
            _stream.Dispose();
        }

        // Returns the root directory record of the Joliet volume descriptor.
        private byte[] FindJolietRoot()
        {
            for (int sector = FirstDescriptor; sector < FirstDescriptor + 64; sector++)
            {
                byte[] descriptor = ReadBytes((long)sector * SectorSize, SectorSize);
                if (Encoding.ASCII.GetString(descriptor, 1, 5) != "CD001")
                {
                    break;
                }

                byte type = descriptor[0];
                if (type == 255)
                {
                    break;
                }

                if (type == 1)
                {
                    VolumeLabel = Encoding.ASCII.GetString(descriptor, 40, 32).Trim(' ', '\0');
                }

                // A supplementary descriptor is Joliet when its escape
                // sequence selects UCS-2: "%/@", "%/C" or "%/E".
                if (type == 2 && descriptor[88] == 0x25 && descriptor[89] == 0x2F
                    && (descriptor[90] == 0x40 || descriptor[90] == 0x43 || descriptor[90] == 0x45))
                {
                    if (BitConverter.ToUInt16(descriptor, 128) != SectorSize)
                    {
                        throw new InvalidDataException("Unsupported block size in the image.");
                    }

                    var root = new byte[34];
                    Array.Copy(descriptor, 156, root, 0, root.Length);
                    return root;
                }
            }

            throw new InvalidDataException("The image has no Joliet directory.");
        }

        private void ReadDirectory(string prefix, uint block, uint length, int depth)
        {
            if (depth > MaximumDepth)
            {
                throw new InvalidDataException("The image nests folders too deeply.");
            }

            byte[] data = ReadBytes((long)block * SectorSize, (int)length);
            IsoFile continued = null;
            int position = 0;

            while (position < data.Length)
            {
                int recordLength = data[position];
                if (recordLength == 0)
                {
                    // Records never cross a sector; the rest of this one is padding.
                    position = (position / SectorSize + 1) * SectorSize;
                    continue;
                }

                if (recordLength < 34 || position + recordLength > data.Length)
                {
                    throw new InvalidDataException("Damaged directory in the image.");
                }

                uint extent = ReadUInt32(data, position + 2);
                uint size = ReadUInt32(data, position + 10);
                byte flags = data[position + 25];
                int nameLength = data[position + 32];
                bool isSelfOrParent = nameLength == 1 && data[position + 33] <= 1;

                if (!isSelfOrParent)
                {
                    string name = Encoding.BigEndianUnicode.GetString(data, position + 33, nameLength);
                    int version = name.IndexOf(';');
                    if (version >= 0)
                    {
                        name = name.Substring(0, version);
                    }

                    string path = prefix + name;
                    if ((flags & 0x02) != 0)
                    {
                        ReadDirectory(path + "/", extent, size, depth + 1);
                    }
                    else
                    {
                        // A file larger than one extent can hold is listed as
                        // several records in a row; all but the last carry flag 0x80.
                        IsoFile file = continued ?? new IsoFile(path);
                        file.Extents.Add(new KeyValuePair<long, long>((long)extent * SectorSize, size));
                        file.Size += size;
                        if (continued == null)
                        {
                            _files.Add(file);
                        }

                        continued = (flags & 0x80) != 0 ? file : null;
                    }
                }

                position += recordLength;
            }
        }

        private byte[] ReadBytes(long offset, int count)
        {
            if (offset < 0 || offset + count > _stream.Length)
            {
                throw new InvalidDataException("The image is shorter than its directory says.");
            }

            var buffer = new byte[count];
            _stream.Position = offset;
            int done = 0;
            while (done < count)
            {
                int read = _stream.Read(buffer, done, count - done);
                if (read <= 0)
                {
                    throw new InvalidDataException("The image could not be read.");
                }

                done += read;
            }

            return buffer;
        }

        private static uint ReadUInt32(byte[] data, int offset)
        {
            return BitConverter.ToUInt32(data, offset);
        }
    }
}
