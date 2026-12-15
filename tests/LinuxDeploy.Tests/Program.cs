using System;
using System.Linq;
using System.Reflection;

namespace LinuxDeploy.Tests
{
    /// <summary>
    /// Minimal test runner with no dependencies: every public static method
    /// without parameters in a class whose name ends in "Tests" is a test.
    /// The exit code is the number of failed tests.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : null;
            int passed = 0;
            int failed = 0;

            var tests = typeof(Program).Assembly.GetTypes()
                .Where(type => type.Name.EndsWith("Tests", StringComparison.Ordinal))
                .OrderBy(type => type.Name, StringComparer.Ordinal)
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(method => method.GetParameters().Length == 0);

            foreach (MethodInfo test in tests)
            {
                string name = test.DeclaringType.Name + "." + test.Name;
                if (filter != null && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                try
                {
                    test.Invoke(null, null);
                    passed++;
                    Console.WriteLine("ok    " + name);
                }
                catch (TargetInvocationException error)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + name);
                    Console.WriteLine("      " + error.InnerException.GetType().Name + ": "
                        + error.InnerException.Message);
                }
            }

            Console.WriteLine();
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed;
        }
    }
}
