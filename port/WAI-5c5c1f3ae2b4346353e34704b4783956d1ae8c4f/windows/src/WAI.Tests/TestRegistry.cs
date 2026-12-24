using System.Runtime.CompilerServices;
using Microsoft.Win32;
using WAI.App;

namespace WAI.Tests;

/// <summary>Sends every autostart write of this test run to its own key, removed on exit.</summary>
internal static class TestRegistry
{
    [ModuleInitializer]
    internal static void Redirect()
    {
        string root = $@"Software\WAI_Tests_{Environment.ProcessId}";
        Settings.RegistryPrefix = root + @"\";
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
    }
}
