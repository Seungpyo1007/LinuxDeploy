using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LinuxDeploy.Engine.Security
{
    /// <summary>
    /// The SHA-512 password hash of crypt(3), identifier "$6$", as specified
    /// by Ulrich Drepper in "Unix crypt using SHA-256 and SHA-512". It is the
    /// format Linux stores in /etc/shadow, so the password itself never has
    /// to leave this program (SET-3).
    /// </summary>
    public static class Sha512Crypt
    {
        private const string Alphabet = "./0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        private const int Rounds = 5000;
        private const int MaximumSaltLength = 16;

        // Order in which the 64 digest bytes are packed, three per group.
        private static readonly int[] Order =
        {
            0, 21, 42, 22, 43, 1, 44, 2, 23, 3, 24, 45, 25, 46, 4, 47, 5, 26, 6, 27, 48,
            28, 49, 7, 50, 8, 29, 9, 30, 51, 31, 52, 10, 53, 11, 32, 12, 33, 54, 34, 55, 13,
            56, 14, 35, 15, 36, 57, 37, 58, 16, 59, 17, 38, 18, 39, 60, 40, 61, 19, 62, 20, 41,
        };

        /// <summary>Hashes the password with a fresh random salt.</summary>
        public static string Hash(string password)
        {
            var random = new byte[MaximumSaltLength];
            using (var generator = RandomNumberGenerator.Create())
            {
                generator.GetBytes(random);
            }

            var salt = new StringBuilder(MaximumSaltLength);
            foreach (byte value in random)
            {
                salt.Append(Alphabet[value & 0x3F]);
            }

            return Hash(password, salt.ToString());
        }

        public static string Hash(string password, string salt)
        {
            if (password == null)
            {
                throw new ArgumentNullException(nameof(password));
            }

            if (salt.Length > MaximumSaltLength)
            {
                salt = salt.Substring(0, MaximumSaltLength);
            }

            byte[] key = Encoding.UTF8.GetBytes(password);
            byte[] saltBytes = Encoding.ASCII.GetBytes(salt);

            byte[] alternate = Digest(key, saltBytes, key);

            byte[] current;
            using (var stream = new MemoryStream())
            {
                Write(stream, key);
                Write(stream, saltBytes);
                Write(stream, Repeat(alternate, key.Length));
                for (int count = key.Length; count > 0; count >>= 1)
                {
                    Write(stream, (count & 1) != 0 ? alternate : key);
                }

                current = Digest(stream.ToArray());
            }

            byte[] keySequence;
            using (var stream = new MemoryStream())
            {
                for (int i = 0; i < key.Length; i++)
                {
                    Write(stream, key);
                }

                keySequence = Repeat(Digest(stream.ToArray()), key.Length);
            }

            byte[] saltSequence;
            using (var stream = new MemoryStream())
            {
                for (int i = 0; i < 16 + current[0]; i++)
                {
                    Write(stream, saltBytes);
                }

                saltSequence = Repeat(Digest(stream.ToArray()), saltBytes.Length);
            }

            for (int round = 0; round < Rounds; round++)
            {
                using (var stream = new MemoryStream())
                {
                    bool odd = (round & 1) != 0;
                    Write(stream, odd ? keySequence : current);
                    if (round % 3 != 0)
                    {
                        Write(stream, saltSequence);
                    }

                    if (round % 7 != 0)
                    {
                        Write(stream, keySequence);
                    }

                    Write(stream, odd ? current : keySequence);
                    current = Digest(stream.ToArray());
                }
            }

            var result = new StringBuilder("$6$").Append(salt).Append('$');
            for (int i = 0; i < Order.Length; i += 3)
            {
                Encode(result, current[Order[i]], current[Order[i + 1]], current[Order[i + 2]], 4);
            }

            Encode(result, 0, 0, current[63], 2);

            Array.Clear(key, 0, key.Length);
            Array.Clear(keySequence, 0, keySequence.Length);
            return result.ToString();
        }

        private static void Encode(StringBuilder output, byte high, byte middle, byte low, int characters)
        {
            int value = (high << 16) | (middle << 8) | low;
            for (int i = 0; i < characters; i++)
            {
                output.Append(Alphabet[value & 0x3F]);
                value >>= 6;
            }
        }

        // The first `length` bytes of `block` repeated end to end.
        private static byte[] Repeat(byte[] block, int length)
        {
            var result = new byte[length];
            for (int i = 0; i < length; i++)
            {
                result[i] = block[i % block.Length];
            }

            return result;
        }

        private static byte[] Digest(params byte[][] parts)
        {
            using (var hash = SHA512.Create())
            using (var stream = new MemoryStream())
            {
                foreach (byte[] part in parts)
                {
                    Write(stream, part);
                }

                return hash.ComputeHash(stream.ToArray());
            }
        }

        private static void Write(Stream stream, byte[] bytes)
        {
            stream.Write(bytes, 0, bytes.Length);
        }
    }
}
