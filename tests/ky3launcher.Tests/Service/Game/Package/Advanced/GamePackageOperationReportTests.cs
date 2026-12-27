using Launcher.Service.Game.Package.Advanced;
using Xunit;

namespace ky3launcher.Tests.Service.Game.Package.Advanced;

public class GamePackageOperationReportTests
{
    [Fact]
    public void DownloadReportCarriesProgressFields()
    {
        GamePackageOperationReport.Download report = new(12345, 3, "YuanShen.exe");

        Assert.Equal(GamePackageOperationReportKind.Download, report.Kind);
        Assert.Equal(12345, report.BytesRead);
        Assert.Equal(3, report.Chunks);
        Assert.Equal("YuanShen.exe", report.FileName);
    }

    [Fact]
    public void InstallReportHasInstallKind()
    {
        GamePackageOperationReport.Install report = new(99, 1);

        Assert.Equal(GamePackageOperationReportKind.Install, report.Kind);
        Assert.Equal(99, report.BytesRead);
        Assert.Equal(1, report.Chunks);
        Assert.Equal(default!, report.FileName);
    }

    [Fact]
    public void ResetSingleValueOverloadFillsBothTotals()
    {
        GamePackageOperationReport.Reset report = new("正在更新", 120, 5_000_000);

        Assert.Equal(GamePackageOperationReportKind.Reset, report.Kind);
        Assert.Equal("正在更新", report.Title);
        Assert.Equal(120, report.DownloadTotalChunks);
        Assert.Equal(120, report.InstallTotalChunks);
        Assert.Equal(5_000_000, report.DownloadTotalBytes);
        Assert.Equal(5_000_000, report.InstallTotalBytes);
    }

    [Fact]
    public void ResetSeparateChunksOverloadKeepsDownloadAndInstallDistinct()
    {
        GamePackageOperationReport.Reset report = new("正在合并", 100, 80, 4_000_000);

        Assert.Equal(100, report.DownloadTotalChunks);
        Assert.Equal(80, report.InstallTotalChunks);
        Assert.Equal(4_000_000, report.DownloadTotalBytes);
        Assert.Equal(4_000_000, report.InstallTotalBytes);
    }

    [Fact]
    public void ResetFiveValueOverloadIsFullyExplicit()
    {
        GamePackageOperationReport.Reset report = new("校验修复", 100, 80, 4_000_000, 3_500_000);

        Assert.Equal(100, report.DownloadTotalChunks);
        Assert.Equal(80, report.InstallTotalChunks);
        Assert.Equal(4_000_000, report.DownloadTotalBytes);
        Assert.Equal(3_500_000, report.InstallTotalBytes);
    }

    [Fact]
    public void FinishCarriesOperationKindAndRepairedFlag()
    {
        GamePackageOperationReport.Finish finish = new(GamePackageOperationKind.Update, repaired: true);

        Assert.Equal(GamePackageOperationReportKind.Finish, finish.Kind);
        Assert.Equal(GamePackageOperationKind.Update, finish.OperationKind);
        Assert.True(finish.Repaired);

        GamePackageOperationReport.Finish plain = new(GamePackageOperationKind.Predownload);

        Assert.False(plain.Repaired);
        Assert.Equal(GamePackageOperationKind.Predownload, plain.OperationKind);
    }

    [Fact]
    public void AbortCarriesReason()
    {
        GamePackageOperationReport.Abort report = new("磁盘空间不足");

        Assert.Equal(GamePackageOperationReportKind.Abort, report.Kind);
        Assert.Equal("磁盘空间不足", report.Reason);
    }
}
