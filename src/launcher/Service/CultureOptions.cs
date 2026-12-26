//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using Launcher.Core.Property;
using Launcher.Core.Setting;
using Launcher.Model;
using Launcher.Service.Abstraction;
using System.Collections.Immutable;
using System.Globalization;

namespace Launcher.Service;

[Service(ServiceLifetime.Singleton)]
internal sealed partial class CultureOptions : DbStoreOptions
{
    [GeneratedConstructor(CallBaseConstructor = true)]
    public partial CultureOptions(IServiceProvider serviceProvider);

    public static ImmutableArray<NameCultureInfoValue> Cultures { get; } = SupportedCultures.GetValues();

    [field: MaybeNull]
    public IObservableProperty<CultureInfo> CurrentCulture { get => field ??= CreatePropertyForClassUsingCustom(SettingKeys.PrimaryLanguage, CultureInfo.CurrentCulture, CultureInfo.GetCultureInfo, static v => v.Name); }

    public CultureInfo SystemCulture { get; set; } = default!;

    public string LocaleName { get => LocaleNames.GetLocaleName(CurrentCulture.Value); }

    public string LanguageCode
    {
        get
        {
            string localeName = LocaleName;
            if (!LocaleNames.TryGetLanguageCodeFromLocaleName(localeName, out string? languageCode))
            {
                throw new KeyNotFoundException($"Invalid localeName: '{localeName}'");
            }

            return languageCode;
        }
    }
}
