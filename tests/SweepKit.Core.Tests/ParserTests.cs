using SweepKit.Core.Drivers;
using SweepKit.Core.WinSxS;

namespace SweepKit.Core.Tests;

public sealed class PnputilParserTests
{
    private const string EnglishOutput =
        """
        Published Name:     oem1.inf
        Original Name:      amdpcidev.inf
        Provider Name:      Advanced Micro Devices
        Class Name:         System
        Class GUID:         {4d36e97d-e325-11ce-bfc1-08002be10318}
        Driver Version:     05/18/2021 1.0.0.83
        Signer Name:        Microsoft Windows Hardware Compatibility Publisher

        Published Name:     oem11.inf
        Original Name:      amdpcidev.inf
        Provider Name:      Advanced Micro Devices
        Class Name:         System
        Class GUID:         {4d36e97d-e325-11ce-bfc1-08002be10318}
        Driver Version:     09/09/2025 1.0.0.90
        Signer Name:        Microsoft Windows Hardware Compatibility Publisher
        """;

    private const string PortugueseOutput =
        """
        Nome Publicado:     oem10.inf
        Nome Original:      amdgpio2.inf
        Nome do Provedor:      Advanced Micro Devices, Inc
        Nome da Classe:         System
        GUID de Classe:         {4d36e97d-e325-11ce-bfc1-08002be10318}
        Versão do Driver:     03/22/2026 2.2.0.137
        Nome do Signatário:        Microsoft Windows Hardware Compatibility Publisher
        """;

    [Fact]
    public void Parses_english_blocks_without_localized_labels()
    {
        var packages = PnputilParser.Parse(EnglishOutput);

        Assert.Equal(2, packages.Count);
        Assert.All(packages, package => Assert.Equal("amdpcidev.inf", package.OriginalName));
        Assert.All(packages, package => Assert.Equal("Advanced Micro Devices", package.Provider));
        Assert.Equal("System", packages[0].ClassName);
    }

    [Fact]
    public void Parses_portuguese_blocks()
    {
        var package = Assert.Single(PnputilParser.Parse(PortugueseOutput));

        Assert.Equal("oem10.inf", package.PublishedName);
        Assert.Equal("amdgpio2.inf", package.OriginalName);
        Assert.Equal("2.2.0.137", package.Version);
    }

    [Fact]
    public void Keeps_the_newest_version_in_a_superseded_group()
    {
        var packages = PnputilParser
            .Parse(EnglishOutput)
            .Select(package => package with { SizeBytes = package.Version == "1.0.0.83" ? 10 : 20 })
            .ToList();

        var group = Assert.Single(PnputilParser.FindSuperseded(packages));

        Assert.Equal("oem11.inf", group.KeepPublishedName);
        Assert.Single(group.OldPackages);
        Assert.Equal("1.0.0.83", group.OldPackages[0].Version);
        Assert.Equal(10, group.ReclaimableBytes);
    }
}

public sealed class ComponentStoreParserTests
{
    private const string Output =
        """
        Windows Explorer Reported Size of Component Store : 16.58 GB
        Actual Size of Component Store : 15.91 GB
            Shared with Windows : 7.84 GB
            Backups and Disabled Features : 8.07 GB
            Cache and Temporary Data :  0 bytes
        Number of Reclaimable Packages : 0
        Component Store Cleanup Recommended : No
        """;

    [Fact]
    public void Parses_dism_sizes_and_recommendation()
    {
        var report = ComponentStoreParser.Parse(Output);

        Assert.True(report.Parsed);
        Assert.Equal(16292, report.ActualMb);
        Assert.Equal(8028, report.SharedMb);
        Assert.Equal(8264, report.BackupsMb);
        Assert.Equal(0, report.CacheMb);
        Assert.Equal(0, report.ReclaimablePackages);
        Assert.False(report.CleanupRecommended);
    }

    [Fact]
    public void Marks_unparseable_output()
    {
        var report = ComponentStoreParser.Parse("Error: 740", exitCode: 740);

        Assert.False(report.Parsed);
        Assert.Equal(740, report.ExitCode);
    }
}
