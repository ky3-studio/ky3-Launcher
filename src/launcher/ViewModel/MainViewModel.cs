//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Launcher.Core;
using Launcher.Core.ApplicationModel;
using Launcher.Core.LifeCycle;
using Launcher.Core.Logging;
using Launcher.Service;
using Launcher.Service.BackgroundActivity;
using Launcher.Service.Constants;
using Launcher.Service.Metadata;
using Launcher.Service.Notification;
using Launcher.Service.RedeemCode;
using Launcher.Service.RemoteConfig;
using Launcher.Core.IO.Http.Proxy;
using Launcher.Factory.ContentDialog;
using Launcher.Service.Update;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace Launcher.ViewModel;

[BindableCustomPropertyProvider]
[Service(ServiceLifetime.Transient)]
internal sealed partial class MainViewModel : Abstraction.ViewModel, IDisposable
{
    private readonly ICurrentXamlWindowReference currentXamlWindowReference;
    private readonly IMetadataService metadataService;
    private readonly IUpdateService updateService;
    private readonly IContentDialogFactory contentDialogFactory;
    private readonly ITaskContext taskContext;
    private readonly IMessenger messenger;
    private CancellationTokenSource? updateCheckCts;

    internal static readonly SemaphoreSlim s_patchDownloadLock = new(1, 1);

    [GeneratedConstructor]
    public partial MainViewModel(IServiceProvider serviceProvider);

    public static string? Title { get => LauncherRuntime.GetDisplayName(); }

    [ObservableProperty]
    public partial bool IsUpdateReady { get; set; }

    [ObservableProperty]
    public partial int UpdateReadyNotifyToken { get; set; }

    public partial AppOptions AppOptions { get; }

    public partial BackgroundActivityOptions BackgroundActivityOptions { get; }

    public partial RedeemCodeService RedeemCodeService { get; }

    public override void Dispose()
    {
        using (CriticalSection.Enter())
        {
            Uninitialize();
        }

        base.Dispose();
    }

    protected override async ValueTask<bool> LoadOverrideAsync(CancellationToken token)
    {
        CleanUpdateCache();
        ShowUpdateLogWindowAfterUpdate();
        NotifyIfDataFolderHasReparsePoint();

#pragma warning disable CA2012
        RedeemCodeService.RefreshAsync().SafeForget();
#pragma warning restore CA2012
        CancellationTokenSource nextCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        CancellationToken updateCheckToken = nextCts.Token;
        CancellationTokenSource? previousCts = Interlocked.Exchange(ref updateCheckCts, nextCts);
        if (previousCts is not null)
        {
            previousCts.Cancel();
            previousCts.Dispose();
        }

        CheckAndPrepareUpdateAsync(skipDelay: false, token: updateCheckToken).SafeForget();
        StartPeriodicUpdateCheckAsync(updateCheckToken).SafeForget();

        return true;
    }

    protected override void UninitializeOverride()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref updateCheckCts, null);
        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private static void CleanUpdateCache()
    {
        try
        {
            string updateCacheDir = Path.Combine(LauncherRuntime.DataDirectory, "UpdateCache");
            if (Directory.Exists(updateCacheDir))
            {
                Directory.Delete(updateCacheDir, true);
            }
        }
        catch
        {
            // Best effort cleanup, ignore errors
        }
    }

    [Command("RestartToUpdateCommand")]
    private void RestartToUpdate()
    {
        try
        {
            string updateFilesDir = Path.Combine(LauncherRuntime.DataDirectory, "UpdateCache", "files");
            if (!Directory.Exists(updateFilesDir))
            {
                return;
            }

            string appDir = PackageIdentityAdapter.AppDirectory;
            string updaterPath = UpdateRestarter.ResolveUpdaterPath(updateFilesDir, appDir);

            if (!File.Exists(updaterPath))
            {
                return;
            }

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Launching updater: {updaterPath}", "MainViewModel.Command"));
            Process.Start(UpdateRestarter.CreateStartInfo(updaterPath, updateFilesDir, appDir));

            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            // Win32Exception with NativeErrorCode 1223 = user cancelled UAC prompt
            if (ex is System.ComponentModel.Win32Exception w32 && w32.NativeErrorCode == 1223)
            {
                return;
            }

            if (ex is System.ComponentModel.Win32Exception)
            {
                SentrySdk.AddBreadcrumb($"Updater start blocked: {ex.Message}", category: "Update", level: BreadcrumbLevel.Warning);
                messenger.Send(InfoBarMessage.Warning(SH.ViewModelMainUpdateRestartFailed));
                return;
            }

            SentrySdk.CaptureException(ex);
            messenger.Send(InfoBarMessage.Warning(SH.ViewModelMainUpdateRestartFailed));
        }
    }

    private async Task StartPeriodicUpdateCheckAsync(CancellationToken token)
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromMinutes(LauncherApiConstants.UpdateCheckIntervalMinutes));
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                if (IsUpdateReady)
                {
                    break;
                }

                await CheckAndPrepareUpdateAsync(skipDelay: true, token: token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task CheckAndPrepareUpdateAsync(bool skipDelay = false, CancellationToken token = default)
    {
        try
        {
            if (!skipDelay)
            {
                await Task.Delay(3000, token).ConfigureAwait(false);
            }

            CheckUpdateResult result = await updateService.CheckUpdateAsync(token).ConfigureAwait(false);

            if (result.Kind is not CheckUpdateResultKind.UpdateAvailable)
            {
                return;
            }

            if (result.PackageInformation is null)
            {
                return;
            }

            await taskContext.SwitchToMainThreadAsync();

            // Window may have been closed during the background check
            if (currentXamlWindowReference.Window is null || currentXamlWindowReference.XamlRoot is null)
            {
                return;
            }

            Microsoft.UI.Xaml.Controls.ContentDialog updatePromptDialog = new()
            {
                XamlRoot = currentXamlWindowReference.XamlRoot,
                Title = SH.ViewModelMainUpdateMandatoryTitle,
                Content = SH.FormatViewModelMainUpdateMandatoryContent(result.PackageInformation.Version.ToString()),
                DefaultButton = ContentDialogButton.Primary,
                PrimaryButtonText = SH.ViewModelMainUpdateNowButton,
                CloseButtonText = SH.ViewModelMainUpdateLaterButton,
                RequestedTheme = currentXamlWindowReference.RequestedTheme,
            };
            ContentDialogResult dialogResult = await contentDialogFactory.EnqueueAndShowAsync(updatePromptDialog).ShowTask.ConfigureAwait(false);

            if (string.IsNullOrEmpty(result.PackageInformation.PatchUrl) ||
                string.IsNullOrEmpty(result.PackageInformation.PatchSha256))
            {
                messenger.Send(InfoBarMessage.Warning(SH.ViewModelMainUpdatePatchNotAvailable));
                return;
            }

            if (dialogResult is ContentDialogResult.Primary)
            {
                ContentDialog progressDialog = await contentDialogFactory
                    .CreateForIndeterminateProgressAsync(SH.ViewModelMainUpdateDownloading)
                    .ConfigureAwait(false);

                await taskContext.SwitchToMainThreadAsync();
                ProgressBar progressBar = new() { Minimum = 0, Maximum = 100, Value = 0 };
                TextBlock statusText = new()
                {
                    Text = SH.ViewModelMainUpdateDownloading,
                    Margin = new Microsoft.UI.Xaml.Thickness(0, 8, 0, 0),
                    FontSize = 12,
                };
                progressDialog.Content = new StackPanel
                {
                    Spacing = 4,
                    Children = { progressBar, statusText },
                };

                Progress<double> progress = new(p =>
                {
                    progressBar.Value = p;
                    if (p >= 95)
                    {
                        statusText.Text = SH.ViewModelMainUpdateExtracting;
                    }
                    else if (p >= 90)
                    {
                        statusText.Text = SH.ViewModelMainUpdateVerifying;
                    }
                });

                bool patchSuccess;
                using (await contentDialogFactory.BlockAsync(progressDialog).ConfigureAwait(false))
                {
                    patchSuccess = await DownloadAndExtractPatchAsync(result.PackageInformation, progress, token).ConfigureAwait(false);
                }

                if (patchSuccess)
                {
                    await taskContext.SwitchToMainThreadAsync();
                    RestartToUpdate();
                }
                else
                {
                    await taskContext.SwitchToMainThreadAsync();
                    messenger.Send(InfoBarMessage.Warning(SH.ViewModelMainUpdateDownloadFailed));
                }
            }
            else
            {
                bool patchSuccess = await DownloadAndExtractPatchAsync(result.PackageInformation, token: token).ConfigureAwait(false);
                if (patchSuccess)
                {
                    await taskContext.SwitchToMainThreadAsync();
                    IsUpdateReady = true;
                    UpdateReadyNotifyToken++;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
        }
    }

    internal static async Task<bool> DownloadAndExtractPatchAsync(Web.Launcher.LauncherPackageInformation packageInfo, IProgress<double>? progress = null, CancellationToken token = default)
    {
        await s_patchDownloadLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string updateCacheDir = Path.Combine(LauncherRuntime.DataDirectory, "UpdateCache");
            string filesDir = Path.Combine(updateCacheDir, "files");
            string versionMarker = Path.Combine(updateCacheDir, "version.txt");

            if (Directory.Exists(filesDir) && File.Exists(versionMarker))
            {
                string cachedVersion = await File.ReadAllTextAsync(versionMarker, token).ConfigureAwait(false);
                if (cachedVersion.Trim() == packageInfo.Version.ToString())
                {
                    progress?.Report(100);
                    return true;
                }
            }

            if (Directory.Exists(filesDir))
            {
                Directory.Delete(filesDir, true);
            }

            Directory.CreateDirectory(updateCacheDir);

            string patchUrl = packageInfo.PatchUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? packageInfo.PatchUrl
                : $"{BackendApiRoutes.ServerRoot}{packageInfo.PatchUrl}";

            string patchZipPath = Path.Combine(updateCacheDir, "patch.zip");

#pragma warning disable CA5359
            SocketsHttpHandler handler = new()
            {
                SslOptions = new System.Net.Security.SslClientAuthenticationOptions
                {
                    RemoteCertificateValidationCallback = static (sender, cert, _, sslPolicyErrors) =>
                        sslPolicyErrors == System.Net.Security.SslPolicyErrors.None
                        || (cert is not null
                            && sender is System.Net.Security.SslStream sslStream
                            && BackendApiRoutes.IsSelfSignedBackendHost(sslStream.TargetHostName)),
                },
                Proxy = HttpProxyUsingSystemProxy.Instance,
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                ConnectTimeout = TimeSpan.FromSeconds(30),
            };
#pragma warning restore CA5359

            using HttpClient client = new(handler) { Timeout = Timeout.InfiniteTimeSpan };

            const int maxRetries = 5;
            bool downloaded = false;
            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                try
                {
                    long existingBytes = 0;
                    if (File.Exists(patchZipPath))
                    {
                        existingBytes = new FileInfo(patchZipPath).Length;
                    }

                    using HttpRequestMessage request = new(HttpMethod.Get, patchUrl.ToUri());
                    if (existingBytes > 0)
                    {
                        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existingBytes, null);
                    }

                    using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);

                    if (response.StatusCode is System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
                    {
                        // Server file changed, discard partial download and retry from scratch
                        File.Delete(patchZipPath);
                        continue;
                    }

                    long totalBytes;
                    long downloadedBytes;
                    FileMode fileMode;

                    if (response.StatusCode is System.Net.HttpStatusCode.PartialContent && existingBytes > 0)
                    {
                        totalBytes = existingBytes + (response.Content.Headers.ContentLength ?? 0);
                        downloadedBytes = existingBytes;
                        fileMode = FileMode.Append;
                    }
                    else
                    {
                        response.EnsureSuccessStatusCode();
                        totalBytes = response.Content.Headers.ContentLength ?? 0;
                        downloadedBytes = 0;
                        fileMode = FileMode.Create;
                    }

                    using (Stream netStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                    using (FileStream fileStream = new(patchZipPath, fileMode, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[81920];
                        int bytesRead;
                        while ((bytesRead = await netStream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                        {
                            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), token).ConfigureAwait(false);
                            downloadedBytes += bytesRead;
                            if (totalBytes > 0)
                            {
                                progress?.Report((double)downloadedBytes / totalBytes * 90);
                            }
                        }
                    }

                    downloaded = true;
                    break;
                }
                catch (Exception) when (attempt < maxRetries - 1)
                {
                    await Task.Delay(2000 * (attempt + 1), token).ConfigureAwait(false);
                }
            }

            if (!downloaded || !File.Exists(patchZipPath))
            {
                return false;
            }

            progress?.Report(92);

            string hashHex;
            using (FileStream hashStream = File.OpenRead(patchZipPath))
            {
                byte[] hashBytes = await SHA256.HashDataAsync(hashStream, token).ConfigureAwait(false);
                hashHex = Convert.ToHexString(hashBytes);
            }

            if (!string.Equals(hashHex, packageInfo.PatchSha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(patchZipPath);
                return false;
            }

            progress?.Report(95);

            try
            {
                ZipFile.ExtractToDirectory(patchZipPath, filesDir, true);
            }
            catch (Exception ex)
            {
                if (Directory.Exists(filesDir))
                {
                    Directory.Delete(filesDir, true);
                }

                File.Delete(patchZipPath);
                SentrySdk.CaptureException(ex);
                return false;
            }

            if (!await PatchVerifier.VerifyAsync(client, filesDir, patchUrl, token).ConfigureAwait(false))
            {
                Directory.Delete(filesDir, true);
                File.Delete(patchZipPath);
                return false;
            }

            await File.WriteAllTextAsync(versionMarker, packageInfo.Version.ToString(), token).ConfigureAwait(false);
            File.Delete(patchZipPath);

            progress?.Report(100);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
            return false;
        }
        finally
        {
            s_patchDownloadLock.Release();
        }
    }

    private void ShowUpdateLogWindowAfterUpdate()
    {
        if (!XamlApplicationLifetime.IsFirstRunAfterUpdate)
        {
            return;
        }

        messenger.Send(InfoBarMessage.Success(SH.ViewModelMainUpdateCompletedTitle, SH.FormatViewModelMainUpdateCompletedContent(LauncherRuntime.Version.ToString())));
    }

    private void NotifyIfDataFolderHasReparsePoint()
    {
        if (new DirectoryInfo(LauncherRuntime.DataDirectory).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug("Data folder has reparse point", "MainViewModel.Command"));
            messenger.Send(InfoBarMessage.Warning(SH.FormatViewModelTitleDataFolderHasReparsepoint(LauncherRuntime.DataDirectory)));
        }
    }
}
