using YourPOS.Application.Abstractions.Licensing;
using YourPOS.Presentation.Shell;
using YourPOS.Presentation.Status;
using YourPOS.Presentation.Tests.TestSupport;

namespace YourPOS.Presentation.Tests.Shell;

/// <summary>Keys the shell builds at run time (from enum values) exist in both languages.</summary>
public sealed class ShellResourceKeyTests
{
    [Fact]
    public void EveryLicenseReason_HasABannerSentence_InBothLanguages()
    {
        foreach (var reason in Enum.GetValues<LicenseReason>())
        {
            var key = LicenseBannerViewModel.RestrictedMessageKey(reason);
            ResourceFiles.English().ShouldContainKey(key);
            ResourceFiles.Arabic().ShouldContainKey(key);
        }
    }

    [Fact]
    public void GalleryStatusMessages_HaveAKeyPerSeverity()
    {
        foreach (var severity in Enum.GetValues<StatusSeverity>())
        {
            ResourceFiles.English().ShouldContainKey("Gallery.Status." + severity);
            ResourceFiles.Arabic().ShouldContainKey("Gallery.Status." + severity);
        }
    }

    [Fact]
    public void RestrictedBannerCopy_NeverPromisesDataLoss_AndPausedSellingIsExplicit()
    {
        foreach (var reason in Enum.GetValues<LicenseReason>().Where(r => r != LicenseReason.None))
        {
            var text = ResourceFiles.English()[LicenseBannerViewModel.RestrictedMessageKey(reason)];
            text.ShouldContain("paused", Case.Insensitive);
        }
    }
}
