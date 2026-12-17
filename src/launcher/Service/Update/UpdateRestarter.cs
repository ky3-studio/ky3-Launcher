//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using System.Diagnostics;
using System.IO;

namespace Launcher.Service.Update;

internal static class UpdateRestarter
{
    public static string ResolveUpdaterPath(string filesDir, string appDir)
    {
        string cachedUpdaterPath = Path.Combine(filesDir, "updater.exe");
        string installedUpdaterPath = Path.Combine(appDir, "updater.exe");

        return File.Exists(cachedUpdaterPath) ? cachedUpdaterPath : installedUpdaterPath;
    }

    public static ProcessStartInfo CreateStartInfo(string updaterPath, string filesDir, string appDir)
    {
        int pid = Environment.ProcessId;
        string exeName = Path.GetFileName(Process.GetCurrentProcess().MainModule?.FileName ?? "launcher.exe");
        string arguments = $"--pid {pid} --source \"{filesDir}\" --target \"{appDir}\" --exe \"{exeName}\"";

        return new ProcessStartInfo
        {
            FileName = updaterPath,
            Arguments = arguments,
            UseShellExecute = true,
        };
    }
}
