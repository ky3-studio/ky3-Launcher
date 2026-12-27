using System.Globalization;
using System.Text.Json;
using Launcher.Core.Text.Json.Annotation;
using Launcher.Core.Text.Json.Converter;
using Launcher.Model.Intrinsic;
using Launcher.Service.GachaLog.UIGF;
using Xunit;

namespace ky3launcher.Tests.Service.GachaLog;

public class UIGFModelTests
{
    private static JsonSerializerOptions CreateOptions() => new()
    {
        Converters =
        {
            new SimpleDateTimeConverter(),
            new UnsafeEnumConverter<GachaType>(JsonEnumHandling.NumberString, JsonEnumHandling.NumberString),
        },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    private const string SampleJson = """
        {
          "info": {
            "uid": "123456789",
            "lang": "zh-cn",
            "region_time_zone": 8,
            "export_timestamp": 1735200000,
            "export_app": "ky3-launcher",
            "export_app_version": "7.3.8.0",
            "uigf_version": "v4.0.0"
          },
          "hk4e": [
            {
              "uid": "123456789",
              "timezone": 8,
              "lang": "zh-cn",
              "list": [
                {
                  "uigf_gacha_type": "301",
                  "gacha_type": "301",
                  "item_id": "10000078",
                  "name": "那维莱特",
                  "item_type": "角色",
                  "rank_type": "5",
                  "count": "1",
                  "time": "2023-09-29 12:34:56",
                  "id": "1700000000000000001"
                }
              ]
            }
          ]
        }
        """;

    [Fact]
    public void DeserializesUigfV4Entry()
    {
        UIGFRoot root = JsonSerializer.Deserialize<UIGFRoot>(SampleJson, CreateOptions())!;

        Assert.Equal("ky3-launcher", root.Info.ExportApp);
        Assert.Equal("7.3.8.0", root.Info.ExportAppVersion);
        Assert.Equal("v4.0.0", root.Info.UIGFVersion);
        Assert.Equal(1735200000, root.Info.ExportTimestamp);
        Assert.Equal(8, root.Info.RegionTimeZone);
        Assert.Equal("123456789", root.Info.Uid);

        Assert.NotNull(root.Hk4e);
        Assert.Null(root.List);
        UIGFEntry entry = root.Hk4e![0];
        Assert.Equal(123456789u, entry.Uid);
        Assert.Equal(8, entry.Timezone);
        Assert.Equal("zh-cn", entry.Language);

        UIGFItem item = entry.List.Single();
        Assert.Equal(GachaType.AvatarEvent, item.UIGFGachaType);
        Assert.Equal(GachaType.AvatarEvent, item.GachaType);
        Assert.Equal("10000078", item.ItemId);
        Assert.Equal("那维莱特", item.Name);
        Assert.Equal("角色", item.ItemType);
        Assert.Equal("5", item.RankType);
        Assert.Equal("1", item.Count);
        Assert.Equal(1700000000000000001L, item.Id);
        Assert.Equal("2023-09-29 12:34:56", item.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void SerializesNumberStringGachaTypeAndFormattedTime()
    {
        UIGFRoot root = new()
        {
            Info = new UIGFInfo
            {
                ExportApp = "ky3-launcher",
                ExportAppVersion = "7.3.8.0",
                ExportTimestamp = 1735200000,
                UIGFVersion = "v4.0.0",
                Uid = "123456789",
            },
            Hk4e =
            [
                new UIGFEntry
                {
                    Uid = 123456789,
                    List =
                    [
                        new UIGFItem
                        {
                            UIGFGachaType = GachaType.WeaponEvent,
                            GachaType = GachaType.WeaponEvent,
                            ItemId = "11509",
                            Time = new DateTime(2023, 10, 26, 8, 0, 0),
                        },
                    ],
                },
            ],
        };

        string json = JsonSerializer.Serialize(root, CreateOptions());

        Assert.Contains("\"uigf_gacha_type\": \"302\"", json);
        Assert.Contains("\"gacha_type\": \"302\"", json);
        Assert.Contains("\"time\": \"2023-10-26 08:00:00\"", json);
        Assert.Contains("\"uid\": \"123456789\"", json);
        Assert.Contains("\"id\": \"0\"", json);

        UIGFRoot back = JsonSerializer.Deserialize<UIGFRoot>(json, CreateOptions())!;
        Assert.Equal(GachaType.WeaponEvent, back.Hk4e![0].List[0].GachaType);
        Assert.Equal(new DateTime(2023, 10, 26, 8, 0, 0), back.Hk4e[0].List[0].Time);
        Assert.Equal(123456789u, back.Hk4e[0].Uid);
    }

    [Fact]
    public void OmitsNullEntryContainers()
    {
        UIGFRoot root = new()
        {
            Info = new UIGFInfo { ExportApp = "ky3-launcher" },
        };

        string json = JsonSerializer.Serialize(root, CreateOptions());

        Assert.Contains("\"info\"", json);
        Assert.DoesNotContain("\"hk4e\"", json);
        Assert.DoesNotContain("\"list\"", json);
    }

    [Theory]
    [InlineData(8, "zh-cn")]
    public void EntryDefaultsMatchUigfCommonRegion(int timezone, string language)
    {
        UIGFEntry entry = new();

        Assert.Equal(timezone, entry.Timezone);
        Assert.Equal(language, entry.Language);
        Assert.Empty(entry.List);
    }
}
