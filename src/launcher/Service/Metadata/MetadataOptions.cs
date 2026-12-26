//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using System.IO;
using System.Reflection;

namespace Launcher.Service.Metadata;

[Service(ServiceLifetime.Singleton)]
internal sealed partial class MetadataOptions
{
    private static readonly Assembly ResourceAssembly = typeof(MetadataOptions).Assembly;
    private static readonly string BundledResourceRoot = Path.Combine(AppContext.BaseDirectory, "Resources", "Metadata");

    private readonly CultureOptions cultureOptions;

    [GeneratedConstructor]
    public partial MetadataOptions(IServiceProvider serviceProvider);

    private IEnumerable<string> GetFallbackResourceDirectories()
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        string[] locales = [cultureOptions.LocaleName, LocaleNames.EN, LocaleNames.CHS];

        foreach (string locale in locales)
        {
            if (seen.Add(locale))
            {
                string dir = Path.Combine(BundledResourceRoot, locale);
                if (Directory.Exists(dir))
                {
                    yield return dir;
                }
            }
        }
    }

    public Stream? TryGetBundledResourceStream(string fileNameWithExtension)
    {
        string baseName = Path.GetFileNameWithoutExtension(fileNameWithExtension);

        foreach (string resourceDir in GetFallbackResourceDirectories())
        {
            string path = Path.Combine(resourceDir, fileNameWithExtension);
            if (File.Exists(path))
            {
                return File.OpenRead(path);
            }

            string wrappedPath = Path.Combine(resourceDir, baseName, fileNameWithExtension);
            if (File.Exists(wrappedPath))
            {
                return File.OpenRead(wrappedPath);
            }
        }

        return null;
    }

    public (string FileName, byte[] Data)[] GetBundledScatteredResources(string directoryName)
    {
        foreach (string resourceDir in GetFallbackResourceDirectories())
        {
            string dir = Path.Combine(resourceDir, directoryName);
            if (!Directory.Exists(dir))
            {
                continue;
            }

            List<(string, byte[])> result = [];
            foreach (string path in Directory.EnumerateFiles(dir, "*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    result.Add((Path.GetFileName(path), File.ReadAllBytes(path)));
                }
                catch
                {
                    continue;
                }
            }

            if (result.Count > 0)
            {
                return [.. result];
            }
        }

        return [];
    }
}
