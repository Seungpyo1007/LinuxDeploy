using System;
using System.Collections.Generic;
using System.IO;

namespace LinuxDeploy.Tests
{
    public sealed class CheckFailedException : Exception
    {
        public CheckFailedException(string message)
            : base(message)
        {
        }
    }

    internal static class Check
    {
        public static void Equal<T>(T expected, T actual, string what = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new CheckFailedException((what == null ? string.Empty : what + ": ")
                    + "expected <" + expected + "> but was <" + actual + ">");
            }
        }

        public static void True(bool condition, string what)
        {
            if (!condition)
            {
                throw new CheckFailedException(what);
            }
        }

        public static void Throws<T>(Action action, string what)
            where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }

            throw new CheckFailedException(what + ": expected " + typeof(T).Name);
        }

        /// <summary>An empty folder that is removed when disposed.</summary>
        public static TempFolder Folder() => new TempFolder();

        /// <summary>Folder that holds the sample files of the tests.</summary>
        public static string Samples
        {
            get
            {
                // The tests run from bin\<Configuration>; walk up to the repository.
                string folder = AppDomain.CurrentDomain.BaseDirectory;
                while (folder != null && !Directory.Exists(Path.Combine(folder, "tests", "LinuxDeploy.Tests", "Samples")))
                {
                    folder = Path.GetDirectoryName(folder);
                }

                if (folder == null)
                {
                    throw new CheckFailedException("The Samples folder was not found.");
                }

                return Path.Combine(folder, "tests", "LinuxDeploy.Tests", "Samples");
            }
        }
    }

    internal sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LinuxDeploy.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose()
        {
            // A program a test started can hold a file for a moment longer.
            for (int attempt = 0; attempt < 5 && !TryDelete(); attempt++)
            {
                System.Threading.Thread.Sleep(200);
            }
        }

        private bool TryDelete()
        {
            try
            {
                // A read-only file would keep the whole folder from going.
                foreach (string file in Directory.GetFiles(Path, "*", SearchOption.AllDirectories))
                {
                    System.IO.File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(Path, true);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
