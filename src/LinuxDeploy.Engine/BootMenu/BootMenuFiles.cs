using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace LinuxDeploy.Engine.BootMenu
{
    /// <summary>
    /// The boot menu as files for the staging partition. The installer copies
    /// them to the Linux boot partition and writes the menu's settings.
    /// </summary>
    public static class BootMenuFiles
    {
        public const string ProgramPath = "linuxdeploy/boot/menu.efi";
        public const string PicturesPath = "linuxdeploy/boot/menu.bin";

        private const string ProgramResource = "LinuxDeploy.Engine.BootMenu.menu.efi";

        public static IDictionary<string, byte[]> Build(string linuxName)
        {
            return new Dictionary<string, byte[]>
            {
                [ProgramPath] = LoadProgram(),
                [PicturesPath] = BootMenuArt.Build(linuxName),
            };
        }

        private static byte[] LoadProgram()
        {
            Assembly assembly = typeof(BootMenuFiles).Assembly;
            using (Stream resource = assembly.GetManifestResourceStream(ProgramResource))
            using (var copy = new MemoryStream())
            {
                resource.CopyTo(copy);
                return copy.ToArray();
            }
        }
    }
}
