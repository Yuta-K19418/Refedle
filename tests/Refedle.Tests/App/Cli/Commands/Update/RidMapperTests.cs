using System.Runtime.InteropServices;
using AwesomeAssertions;
using Refedle.App.Cli.Commands.Update;
using Refedle.Engine;

namespace Refedle.Tests.App.Cli.Commands.Update;

public sealed class RidMapperTests
{
    public static TheoryData<string, Architecture, string> SupportedCombinations => new()
    {
        { "OSX", Architecture.Arm64, "osx-arm64" },
        { "LINUX", Architecture.X64, "linux-x64" },
        { "LINUX", Architecture.Arm64, "linux-arm64" },
    };

    public static TheoryData<string, Architecture, string> UnsupportedCombinations => new()
    {
        { "OSX", Architecture.X64, "macOS on Intel (osx-x64) is not supported. Build from source: https://github.com/Yuta-K19418/Refedle" },
        { "WINDOWS", Architecture.X64, "Windows is not supported by 'refedle update'. Download the archive from https://github.com/Yuta-K19418/Refedle/releases and replace the binary manually." },
        { "LINUX", Architecture.X86, "Unsupported platform/architecture: LINUX X86." },
        { "FreeBSD", Architecture.Arm64, "Unsupported platform/architecture: FreeBSD Arm64." },
    };

    [Theory]
    [MemberData(nameof(SupportedCombinations))]
    public void Resolve_WithSupportedCombination_ReturnsRid(string platformName, Architecture architecture, string expectedRid)
    {
        // Arrange
        OSPlatform platform = OSPlatform.Create(platformName);

        // Act
        Result<string> result = RidMapper.Resolve(platform, architecture);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expectedRid);
    }

    [Theory]
    [MemberData(nameof(UnsupportedCombinations))]
    public void Resolve_WithUnsupportedCombination_FailsWithExplanation(string platformName, Architecture architecture, string expectedMessage)
    {
        // Arrange
        OSPlatform platform = OSPlatform.Create(platformName);

        // Act
        Result<string> result = RidMapper.Resolve(platform, architecture);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(expectedMessage);
    }
}
