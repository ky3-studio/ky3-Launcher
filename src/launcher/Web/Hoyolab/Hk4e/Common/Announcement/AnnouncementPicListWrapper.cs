//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using Launcher.Web.Response;

namespace Launcher.Web.Hoyolab.Hk4e.Common.Announcement;

/// <summary>
/// 资讯分组 (data.pic_list[])，子分组字段是 type_list 而非 list
/// </summary>
[SuppressMessage("", "SA1402")]
internal sealed class AnnouncementPicListWrapper
{
    [JsonPropertyName("type_id")]
    public int TypeId { get; set; }

    [JsonPropertyName("type_label")]
    public string TypeLabel { get; set; } = default!;

    [JsonPropertyName("type_list")]
    public List<AnnouncementPicTypeWrapper>? TypeList { get; set; }
}

/// <summary>
/// 资讯子分组 (data.pic_list[].type_list[])
/// </summary>
[SuppressMessage("", "SA1402")]
internal sealed class AnnouncementPicTypeWrapper : ListWrapper<Announcement>
{
    [JsonPropertyName("pic_type")]
    public int PicType { get; set; }
}
