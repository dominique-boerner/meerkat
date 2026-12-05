namespace Meerkat.Platform.Linux.Tests;

/// <summary>Against folders made up like those of the kernel.</summary>
public sealed class LinuxPowerStatusTests : IDisposable
{
    private readonly TemporaryDirectory _supplies = new();

    public void Dispose() => _supplies.Dispose();

    [Fact]
    public void ABatteryThatIsUsedUp_MeansOnBattery()
    {
        Supply("AC", ("type", "Mains"), ("online", "0"));
        Supply("BAT0", ("type", "Battery"), ("status", "Discharging"));

        Assert.True(new LinuxPowerStatus(_supplies.Path).IsOnBattery);
    }

    [Theory]
    [InlineData("Charging")]
    [InlineData("Full")]
    [InlineData("Not charging")]
    public void ABatteryThatIsNotUsedUp_MeansPluggedIn(string status)
    {
        Supply("AC", ("type", "Mains"), ("online", "1"));
        Supply("BAT0", ("type", "Battery"), ("status", status));

        Assert.False(new LinuxPowerStatus(_supplies.Path).IsOnBattery);
    }

    // The battery of a mouse discharges while the computer is plugged in.
    [Fact]
    public void TheBatteryOfADevice_DoesNotCount()
    {
        Supply("hidpp_battery_0", ("type", "Battery"), ("scope", "Device"), ("status", "Discharging"));

        Assert.False(new LinuxPowerStatus(_supplies.Path).IsOnBattery);
    }

    [Fact]
    public void AComputerWithoutABattery_OrOneThatDoesNotTell_IsNotOnBattery()
    {
        Assert.False(new LinuxPowerStatus(_supplies.Path).IsOnBattery);
        Assert.False(new LinuxPowerStatus(_supplies.File("missing")).IsOnBattery);

        Supply("BAT0", ("type", "Battery"));
        Assert.False(new LinuxPowerStatus(_supplies.Path).IsOnBattery);
    }

    [Fact]
    public void TheRealSystem_Answers()
    {
        _ = new LinuxPowerStatus().IsOnBattery;
    }

    private void Supply(string name, params (string File, string Content)[] files)
    {
        var folder = Directory.CreateDirectory(_supplies.File(name)).FullName;
        foreach (var (file, content) in files)
        {
            // The kernel ends each value with a line break.
            File.WriteAllText(Path.Combine(folder, file), content + "\n");
        }
    }
}
