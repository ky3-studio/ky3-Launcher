//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using Launcher.Core;
using Launcher.Core.ExceptionService;
using Launcher.Core.Setting;
using Launcher.Service.Notification;

namespace Launcher.Service;

[Service(ServiceLifetime.Singleton)]
internal sealed partial class AutoStartService
{
    private const string TaskName = "Launcher AutoStart";
    private static readonly object HelperLoadLock = new();
    private static IntPtr s_helperHandle;

    public AutoStartService(IServiceProvider serviceProvider) { }

    public static bool IsStartupEnabled()
    {
        try
        {
            return LocalSetting.Get(SettingKeys.StartupEnabled, false);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsRunElevatedEnabled()
    {
        try
        {
            return LocalSetting.Get(SettingKeys.RunElevated, false);
        }
        catch
        {
            return false;
        }
    }

    public static void EnsureUpToDate()
    {
        try
        {
            bool enable = IsStartupEnabled();
            bool expectedRunElevated = IsRunElevatedEnabled();

            if (!enable)
            {
                return;
            }

            if (!TryUseNativeHelper(out _))
            {
                return;
            }

            bool taskActive;
            try
            {
                taskActive = NativeMethods.is_auto_start_task_active_for_this_user();
            }
            catch (Exception ex)
            {
                SentrySdk.AddBreadcrumb($"is_auto_start_task_active check failed: {ex.Message}", category: "AutoStart", level: BreadcrumbLevel.Warning);
                taskActive = false;
            }

            bool taskExecutableValid;
            bool taskExecutableMatchesCurrent;
            try
            {
                taskExecutableValid = AutoStartService.TryGetAutoStartTaskExecutablePath(out string? taskExePath)
                    && !string.IsNullOrWhiteSpace(taskExePath)
                    && File.Exists(taskExePath);

                taskExecutableMatchesCurrent = taskExecutableValid && IsExecutablePathMatchCurrent(taskExePath!);
            }
            catch
            {
                taskExecutableValid = false;
                taskExecutableMatchesCurrent = false;
            }

            if (!taskActive)
            {
                if (!LauncherRuntime.IsProcessElevated)
                {
                    return;
                }

                SetStartup(true, expectedRunElevated);
                return;
            }

            bool taskElevatedMatches;
            try
            {
                bool taskRunElevated = NativeMethods.is_auto_start_task_run_elevated_for_this_user();
                taskElevatedMatches = taskRunElevated == expectedRunElevated;
            }
            catch
            {
                taskElevatedMatches = false;
            }

            if (!taskExecutableValid || !taskExecutableMatchesCurrent || !taskElevatedMatches)
            {
                if (!LauncherRuntime.IsProcessElevated)
                {
                    return;
                }

                SetStartup(true, expectedRunElevated);
            }
        }
        catch (Exception ex)
        {
            SentrySdk.AddBreadcrumb($"EnsureUpToDate failed: {ex.Message}", category: "AutoStart", level: BreadcrumbLevel.Warning);
        }
    }

    private static bool IsExecutablePathMatchCurrent(string taskExePath)
    {
        string currentPath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (string.IsNullOrEmpty(currentPath) || string.IsNullOrEmpty(taskExePath))
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetFullPath(taskExePath), Path.GetFullPath(currentPath), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(taskExePath, currentPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool TryGetAutoStartTaskExecutablePath(out string? taskPath)
    {
        taskPath = null;

        char[] buffer = ArrayPool<char>.Shared.Rent(1024);
        try
        {
            if (!NativeMethods.TryGetAutoStartTaskExecutablePath(buffer))
            {
                return false;
            }

            int idx = Array.IndexOf(buffer, '\0');
            if (idx < 0)
            {
                idx = buffer.Length;
            }

            taskPath = new(buffer, 0, idx);
            return true;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    public static void EnsureValidityAsync() => EnsureUpToDate();

    public static void SyncAutoStartPrivilegeSettings()
    {
        try
        {
            if (!IsStartupEnabled())
            {
                return;
            }

            EnsureUpToDate();
        }
        catch (Exception ex)
        {
            SentrySdk.AddBreadcrumb($"SyncAutoStartPrivilegeSettings failed: {ex.Message}", category: "AutoStart", level: BreadcrumbLevel.Warning);
        }
    }

    public static bool SetStartup(bool enable, bool runElevated)
    {
        try
        {
            if (enable)
            {
                if (!RegisterAutoStartTask(runElevated))
                {
                    LocalSetting.Set(SettingKeys.StartupEnabled, false);
                    return false;
                }
            }
            else
            {
                UnregisterAutoStartTask();
            }

            LocalSetting.Set(SettingKeys.StartupEnabled, enable);
            LocalSetting.Set(SettingKeys.RunElevated, runElevated);
            return true;
        }
        catch (Exception ex)
        {
            try { SentrySdk.CaptureException(ex); } catch (Exception) { }
            throw;
        }
    }

    public static bool IsExecutablePathValid()
    {
        try
        {
            if (!IsStartupEnabled())
            {
                return true;
            }

            if (!TryUseNativeHelper(out _))
            {
                return true;
            }

            return NativeMethods.is_auto_start_task_active_for_this_user();
        }
        catch
        {
            return false;
        }
    }

    private static bool TryUseNativeHelper(out string? reason)
    {
        reason = null;
        if (Volatile.Read(ref s_helperHandle) != IntPtr.Zero)
        {
            return true;
        }

        lock (HelperLoadLock)
        {
            if (s_helperHandle != IntPtr.Zero)
            {
                return true;
            }

            try
            {
                string exeDir = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty) ?? string.Empty;
                string helperPath = Path.Combine(exeDir, "Runner.dll");
                if (!File.Exists(helperPath))
                {
                    reason = "Runner.dll not found.";
                    IMessenger messenger = Ioc.Default.GetRequiredService<IMessenger>();
                    messenger.Send(InfoBarMessage.Error("AutoStart feature is unavailable because Runner.dll is missing."));
                    return false;
                }

                IntPtr h = NativeMethods.LoadLibrary(helperPath);
                if (h == IntPtr.Zero)
                {
                    reason = $"LoadLibrary failed: {Marshal.GetLastWin32Error()}";
                    return false;
                }

                s_helperHandle = h;
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return false;
            }
        }
    }

    private static bool RegisterAutoStartTask(bool runElevated)
    {
        string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty;
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
        {
            throw LauncherException.InvalidOperation("Cannot find executable path to register autostart task.");
        }

        if (TryUseNativeHelper(out _))
        {
            try
            {
                _ = NativeMethods.delete_auto_start_task_for_this_user();

                return NativeMethods.create_auto_start_task_for_this_user(runElevated ? 1 : 0);
            }
            catch (Exception ex)
            {
                try { SentrySdk.CaptureException(ex); } catch (Exception) { }
            }
        }

        return false;
    }

    private static void UnregisterAutoStartTask()
    {
        if (TryUseNativeHelper(out _))
        {
            try
            {
                bool ok = NativeMethods.delete_auto_start_task_for_this_user();
                if (ok)
                {
                    System.Diagnostics.ProcessStartInfo psi = new()
                    {
                        FileName = "schtasks.exe",
                        Arguments = $"/Delete /TN \"{TaskName}\" /F",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                    };

                    using (System.Diagnostics.Process proc = System.Diagnostics.Process.Start(psi)!)
                    {
                        proc.WaitForExit();
                    }

                    return;
                }
            }
            catch
            {
            }
        }
    }

    static partial class NativeMethods
    {
        public static IntPtr LoadLibrary(string lpFileName)
        {
            try
            {
                return System.Runtime.InteropServices.NativeLibrary.Load(lpFileName);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        public static bool FreeLibrary(IntPtr hModule)
        {
            if (hModule == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                System.Runtime.InteropServices.NativeLibrary.Free(hModule);
                return true;
            }
            catch
            {
                return false;
            }
        }

        [LibraryImport("Runner.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool create_auto_start_task_for_this_user(int runElevated);

        [LibraryImport("Runner.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool delete_auto_start_task_for_this_user();

        [LibraryImport("Runner.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool is_auto_start_task_active_for_this_user();

        [LibraryImport("Runner.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool is_auto_start_task_run_elevated_for_this_user();

        [LibraryImport("Runner.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool get_auto_start_task_executable_path_for_this_user([Out] char[] buffer, uint cchBuffer);

        public static bool TryGetAutoStartTaskExecutablePath(char[] buffer)
        {
            return get_auto_start_task_executable_path_for_this_user(buffer, (uint)buffer.Length);
        }
    }
}