using Launcher.Service.GachaLog.QueryProvider;
using Xunit;

namespace ky3launcher.Tests.Service.GachaLog;

public class GachaLogQueryTests
{
    [Theory]
    [InlineData("https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog?region=os_asia&lang=zh-cn", true)]
    [InlineData("https://sg-public-api.hoyoverse.com/gacha_info/api/getGachaLog?REGION=OS_EU", true)]
    [InlineData("https://public-operation-hk4e.mihoyo.com/gacha_info/api/getGachaLog?region=cn_gf01", false)]
    [InlineData("https://api.example.com/getGachaLog", false)]
    public void DetectsOverseaByRegionParameter(string query, bool expected)
    {
        GachaLogQuery gachaLogQuery = new(query);

        Assert.Equal(expected, gachaLogQuery.IsOversea);
        Assert.Equal(query, gachaLogQuery.Query);
        Assert.True(gachaLogQuery.IsInvalid);
        Assert.Equal(string.Empty, gachaLogQuery.Message);
    }

    [Fact]
    public void InvalidCarriesMessageAndHasEmptyQuery()
    {
        GachaLogQuery gachaLogQuery = GachaLogQuery.Invalid("无法从输入中解析链接");

        Assert.Equal(string.Empty, gachaLogQuery.Query);
        Assert.Equal("无法从输入中解析链接", gachaLogQuery.Message);
        Assert.False(gachaLogQuery.IsInvalid);
    }
}
