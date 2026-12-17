//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Launcher.Core.Logging;

namespace Launcher.Service.Update;

internal static class PatchVerifier
{
    public static async ValueTask<bool> VerifyAsync(HttpClient client, string filesDir, string patchUrl, CancellationToken token)
    {
        try
        {
            string manifestUrl = new Uri(new Uri(patchUrl), "manifest.json").ToString();
            PatchManifest? manifest;
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                using HttpResponseMessage response = await client.GetAsync(manifestUrl, timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Patch manifest unavailable: {(int)response.StatusCode}", "PatchVerifier"));
                    return true;
                }

                manifest = JsonSerializer.Deserialize<PatchManifest>(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
            }

            if (manifest is null || manifest.Files.Count is 0)
            {
                return true;
            }

            HashSet<string> excludes = [.. manifest.PatchExcludes];
            int verified = 0;
            foreach ((string relativePath, string expectedHash) in manifest.Files)
            {
                if (excludes.Contains(relativePath))
                {
                    continue;
                }

                string filePath = Path.Combine(filesDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(filePath))
                {
                    Report("missing", relativePath);
                    return false;
                }

                using (FileStream stream = File.OpenRead(filePath))
                {
                    string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
                    if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        Report("mismatch", relativePath);
                        return false;
                    }
                }

                verified++;
            }

            SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Patch files verified: {verified}", "PatchVerifier"));
            return true;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return true;
        }
        catch (Exception ex)
        {
            SentrySdk.CaptureException(ex);
            return true;
        }
    }

    private static void Report(string kind, string relativePath)
    {
        SentrySdk.AddBreadcrumb(BreadcrumbFactory.CreateDebug($"Patch file {kind}: {relativePath}", "PatchVerifier", level: BreadcrumbLevel.Error));
    }
}
