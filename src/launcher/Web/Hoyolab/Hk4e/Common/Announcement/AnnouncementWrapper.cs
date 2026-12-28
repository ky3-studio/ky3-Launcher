//  _  ____   ____  ______    _    _   _          ____  _   _    _    ____  _   _ _   _ _____  _    ___
// | |/ /\ \ / /\ \/ / ___|  / \  | \ | | __  __ / ___|| \ | |  / \  |  _ \| | | | | | |_   _|/ \  / _ \
// | ' /  \ V /  \  /\___ \ / _ \ |  \| | \ \/ / \___ \|  \| | / _ \ | |_) | |_| | | | | | | / _ \| | | |
// | . \   | |   /  \ ___) / ___ \| |\  |  >  <   ___) | |\  |/ ___ \|  __/|  _  | |_| | | |/ ___ \ |_| |
// |_|\_\  |_|  /_/\_\____/_/   \_\_| \_| /_/\_\ |____/|_| \_/_/   \_\_|   |_| |_|\___/  |_/_/   \_\___/
// Copyright (c) DGP Studio. All rights reserved.
// Modified by ky3-studio.
// Licensed under the MIT license.

using Launcher.Core;
using Launcher.Web.Response;
using System.Collections.Immutable;

namespace Launcher.Web.Hoyolab.Hk4e.Common.Announcement;

internal sealed class AnnouncementWrapper : ListWrapper<AnnouncementListWrapper>, IJsonOnDeserialized
{
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("type_list")]
    public List<AnnouncementType> TypeList { get; set; } = default!;

    [JsonPropertyName("alert")]
    public bool Alert { get; set; }

    [JsonPropertyName("alert_id")]
    public int AlertId { get; set; }

    [JsonPropertyName("timezone")]
    public int TimeZone { get; set; }

    [JsonPropertyName("t")]
    public string TimeStamp { get; set; } = default!;

    /// <summary>
    /// 资讯 (图片型卡片) 分组，与公告 List 并列的独立通道
    /// </summary>
    [JsonPropertyName("pic_list")]
    public List<AnnouncementPicListWrapper>? PicList { get; set; }

    [JsonPropertyName("pic_type_list")]
    public List<AnnouncementType>? PicTypeList { get; set; }

    /// <summary>
    /// 资讯 Tab 名称，由服务端按区服语言返回 (国服「资讯」/ 国际服「News」)
    /// </summary>
    [JsonIgnore]
    public string PicTypeName { get; private set; } = string.Empty;

    /// <summary>
    /// 扁平化后的资讯条目 (pic_list[].type_list[].list[])
    /// </summary>
    [JsonIgnore]
    public ImmutableArray<Announcement> PicAnnouncements { get; private set; } = [];

    /// <summary>
    /// 服务器时间与本地时间的差值（用于校准时间）
    /// </summary>
    [JsonIgnore]
    public TimeSpan ServerTimeOffset { get; private set; }

    public void OnDeserialized()
    {
        TimeSpan offset = TimeSpan.FromHours(TimeZone);

        // 计算服务器时间与本地时间的差值
        if (!string.IsNullOrEmpty(TimeStamp) && DateTime.TryParse(TimeStamp, out DateTime serverTime))
        {
            DateTimeOffset serverTimeWithOffset = new(serverTime, offset);
            ServerTimeOffset = serverTimeWithOffset - DateTimeOffset.Now;
        }

        foreach (AnnouncementListWrapper wrapper in List)
        {
            foreach (Announcement item in wrapper.List)
            {
                item.StartTime = UnsafeDateTimeOffset.AdjustOffsetOnly(item.StartTime, offset);
                item.EndTime = UnsafeDateTimeOffset.AdjustOffsetOnly(item.EndTime, offset);
                item.ServerTimeOffset = ServerTimeOffset;
            }
        }

        ImmutableArray<Announcement>.Builder picBuilder = ImmutableArray.CreateBuilder<Announcement>();
        foreach (AnnouncementPicListWrapper wrapper in PicList ?? [])
        {
            foreach (AnnouncementPicTypeWrapper typeWrapper in wrapper.TypeList ?? [])
            {
                foreach (Announcement item in typeWrapper.List)
                {
                    item.StartTime = UnsafeDateTimeOffset.AdjustOffsetOnly(item.StartTime, offset);
                    item.EndTime = UnsafeDateTimeOffset.AdjustOffsetOnly(item.EndTime, offset);
                    item.ServerTimeOffset = ServerTimeOffset;
                    picBuilder.Add(item);
                }
            }
        }

        PicAnnouncements = picBuilder.ToImmutable();

        PicTypeName = PicTypeList is [{ } picType]
            ? picType.MI18NName
            : PicList is [{ } picWrapper] ? picWrapper.TypeLabel : string.Empty;
    }
}
