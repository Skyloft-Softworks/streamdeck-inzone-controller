using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using InzoneDeck.Deck;
using InzoneDeck.Devices;
using InzoneDeck.Hub;
using InzoneDeck.Protocol;
using Newtonsoft.Json.Linq;
using Xunit;

static class Fixture
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", name);
    public static string Text(string name) => File.ReadAllText(Path(name));
    public static byte[] Hex(string s) => s.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray();
}

public class ProtocolTests
{
    [Fact]
    public void Commands_match_recorded_packets()
    {
        Assert.Equal(Fixture.Hex("01 00 FC 08 96 C3 41 22 01 01 00 BE"), Hci.Command(Target.Headset, 0x22, MessageKind.Get, 1, null));
        Assert.Equal(Fixture.Hex("01 00 FC 09 96 C3 41 22 02 65 00 1E 41"), Hci.Command(Target.Headset, 0x22, MessageKind.Set, 0x65, new byte[] { 30 }));
    }

    [Fact]
    public void Events_match_recorded_packets()
    {
        Assert.True(Hci.TryParseEvent(Fixture.Hex("04 FF 0A 00 96 C3 14 22 10 01 00 32 D2"), out var e));
        Assert.Equal(MessageKind.Reply, e.Kind);
        Assert.Equal(1, e.Transaction);
        Assert.Equal(new byte[] { 50 }, e.Param);
        Assert.False(Hci.TryParseEvent(Fixture.Hex("04 FF 0A 00 96 C3 14 22 10 01 00 33 D2"), out _));
    }

    [Fact]
    public void Packets_are_put_together_from_pieces_and_noise()
    {
        var packet = Fixture.Hex("04 FF 0A 00 96 C3 14 22 20 65 00 1E 32");
        var bytes = new byte[] { 0x00, 0x04 }.Concat(packet).Concat(packet).ToArray();
        var assembler = new EventAssembler();
        var found = new List<HciEvent>();
        for (int i = 0; i < bytes.Length; i += 5) found.AddRange(assembler.Push(bytes, i, Math.Min(5, bytes.Length - i)));
        Assert.Equal(2, found.Count);
        Assert.All(found, e => Assert.Equal(30, e.Param[0]));
    }
}

public class SoundFileTests
{
    static ApoConfig Load(string name) => new ApoConfig(Fixture.Text(name));

    [Theory]
    [InlineData("game-fps1-high.yaml"), InlineData("game-flat-spatial.yaml"), InlineData("mic-autogain.yaml")]
    public void Files_survive_unchanged(string name) => Assert.Equal(Fixture.Text(name), Load(name).ToString());

    [Fact]
    public void Existing_files_are_recognised()
    {
        Assert.Equal("FPS1", Equalizer.Detect(Load("game-fps1-high.yaml")));
        Assert.Equal("FLAT", Equalizer.Detect(Load("game-flat-spatial.yaml")));
    }

    // The strongest check there is without the headset: start from one file INZONE Hub wrote and end at another.
    [Fact]
    public void Writing_FPS1_gives_what_Hub_wrote()
    {
        var file = Load("game-flat-spatial.yaml");
        Equalizer.Apply(file, "FPS1", null, false);
        Assert.Equal(EqualizerPart(Fixture.Text("game-fps1-high.yaml")), EqualizerPart(file.ToString()));
    }

    [Fact]
    public void Writing_Flat_gives_what_Hub_wrote()
    {
        var file = Load("game-fps1-high.yaml");
        Equalizer.Apply(file, "FLAT", null, false);
        Assert.Equal(EqualizerPart(Fixture.Text("game-flat-spatial.yaml")), EqualizerPart(file.ToString()));
    }

    static string EqualizerPart(string text) => text.Substring(text.IndexOf("mode_equalizer:"), text.IndexOf("\ndrc:") - text.IndexOf("mode_equalizer:"));

    [Fact]
    public void Every_preset_reads_back()
    {
        foreach (var preset in Equalizer.Presets)
            foreach (var immersive in new[] { false, true })
            {
                var file = Load("game-fps1-high.yaml");
                Equalizer.Apply(file, preset.Id, new[] { 1, -2, 3, -4, 5, -6, 7, -8, 9, -12 }, immersive);
                Assert.Equal(preset.Id, Equalizer.Detect(file));
            }
    }

    [Fact]
    public void Profiles_are_saved_as_Hub_saves_them()
    {
        var text = Encoding.UTF8.GetString(File.ReadAllBytes(Fixture.Path("SoundProfile.json"))).TrimStart('\uFEFF');
        Assert.Equal(text, new SoundProfileFile(text).ToString());
    }
}

/// <summary>A PC folder with INZONE Hub's files in it, for the parts that read and write them.</summary>
public sealed class HubSoundTests : IDisposable, IPlatform
{
    readonly string root = Directory.CreateTempSubdirectory("inzone").FullName;
    readonly AudioEndpoint game = new AudioEndpoint { Id = "{0.0.0.00000000}.{aaaa}" }, mic = new AudioEndpoint { Id = "{0.0.1.00000000}.{bbbb}", Capture = true };
    readonly Model buds = Models.ByKey("buds");
    readonly HubSound sound;

    public HubSoundTests()
    {
        Directory.CreateDirectory(Path.Combine(AppDataFolder, "APO"));
        Directory.CreateDirectory(Path.Combine(AppDataFolder, "VirtualizeUser"));
        File.Copy(Fixture.Path("game-fps1-high.yaml"), Path.Combine(AppDataFolder, "APO", "{aaaa}.yaml"));
        File.Copy(Fixture.Path("mic-plain.yaml"), Path.Combine(AppDataFolder, "APO", "{bbbb}.yaml"));
        File.Copy(Fixture.Path("SoundProfile.json"), Path.Combine(AppDataFolder, "SoundProfile.json"));
        sound = new HubSound(this);
    }

    public void Dispose() => Directory.Delete(root, true);
    public string AppDataFolder => Path.Combine(root, "AppData");
    public string ProgramDataFolder => @"C:\ProgramData\Sony\INZONE Hub";
    public string DataFolder => Path.Combine(root, "Data");
    public IList<Dongle> FindDongles() => new Dongle[0];
    public ITransport Open(Dongle dongle) => throw new NotSupportedException();
    public IList<AudioEndpoint> FindEndpoints() => new AudioEndpoint[0];
    public int? GetVolume(string id) => null;
    public void SetVolume(string id, int percent) { }
    public int? BluetoothBattery(Model model) => null;
    public bool IsHubRunning() => false;
    public string SelectedProfileId { get; set; }
    public bool IsEarTipSoundConfigured() => true;

    string Yaml(string guid) => File.ReadAllText(Path.Combine(AppDataFolder, "APO", guid + ".yaml"));
    void SpatialFile(string name) => File.WriteAllText(Path.Combine(AppDataFolder, "VirtualizeUser", name), "");

    [Fact]
    public void Auto_gain_on_gives_what_Hub_wrote()
    {
        sound.SetAutoGain(mic, true);
        Assert.Equal(Fixture.Text("mic-autogain.yaml"), Yaml("{bbbb}"));
        sound.SetAutoGain(mic, false);
        Assert.Equal(Fixture.Text("mic-plain.yaml"), Yaml("{bbbb}"));
    }

    [Fact]
    public void Dynamic_range_round_trip_returns_to_the_same_file()
    {
        foreach (var level in new[] { "LOW", "OFF", "HIGH" })
        {
            sound.SetDrc(buds, game, level);
            Assert.Equal(level, sound.Read(game, mic).Drc);
            Assert.Equal(level, sound.Profiles()[0].Drc);
        }
        Assert.Equal(Fixture.Text("game-fps1-high.yaml"), Yaml("{aaaa}"));
        Assert.Equal(File.ReadAllBytes(Fixture.Path("SoundProfile.json")), File.ReadAllBytes(Path.Combine(AppDataFolder, "SoundProfile.json")));
    }

    [Fact]
    public void Spatial_sound_uses_the_best_file_there_is()
    {
        Assert.Throws<InvalidOperationException>(() => sound.SetSpatial(buds, game, true));
        SpatialFile("standard_hrtf.hki");
        SpatialFile("WF-G700N_standard_A.ba");
        sound.SetSpatial(buds, game, true);
        Assert.Contains("coef_name_ba: WF-G700N_standard_A.ba\n", Yaml("{aaaa}"));
        SpatialFile("personalized_hrtf.hki");
        SpatialFile("WF-G700N_A.ba");
        sound.SetSpatial(buds, game, true);
        Assert.Contains("coef_name_ba: WF-G700N_A.ba\n", Yaml("{aaaa}"));
        Assert.True(sound.Read(game, mic).Spatial);
        sound.SetSpatial(buds, game, false);
        var expected = Fixture.Text("game-fps1-high.yaml");
        // The test runs on Linux, where the folder is joined with the other slash.
        Assert.Equal(expected, Yaml("{aaaa}").Replace("INZONE Hub/", @"INZONE Hub\"));
    }

    [Fact]
    public void Selecting_a_profile_applies_all_of_it()
    {
        var path = Path.Combine(AppDataFolder, "SoundProfile.json");
        var json = JArray.Parse(File.ReadAllText(path));
        var second = (JObject)json[0].DeepClone();
        second["ProfileID"] = "two"; second["ProfileName"] = "Music"; second["EQPreset"] = "MUSIC_VIDEO"; second["DynamicRangeCompression"] = "OFF";
        json.Add(second);
        File.WriteAllText(path, json.ToString());
        sound.SelectProfile(buds, game, "two");
        var now = sound.Read(game, mic);
        Assert.Equal(("MUSIC_VIDEO", "OFF", "two"), (now.Preset, now.Drc, SelectedProfileId));
        sound.SetPreset(buds, game, "FPS2");
        Assert.Equal(new[] { "FPS1", "FPS2" }, sound.Profiles().Select(p => p.Preset));
    }

    [Fact]
    public void The_original_files_are_kept()
    {
        sound.SetPreset(buds, game, "FPS3");
        sound.SetPreset(buds, game, "FLAT");
        Assert.Equal(Fixture.Text("game-fps1-high.yaml"), File.ReadAllText(Path.Combine(DataFolder, "Backup", "{aaaa}.yaml")));
        Assert.True(File.Exists(Path.Combine(DataFolder, "Backup", "SoundProfile.json")));
    }
}

public class BatteryMemoryTests
{
    static readonly DateTime Now = new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, "1M AGO"), InlineData(-5, "1M AGO"), InlineData(59, "59M AGO"), InlineData(60, "1H AGO"), InlineData(1439, "23H AGO"), InlineData(4400, "3D AGO")]
    public void Ages_are_short(int minutes, string text) =>
        Assert.Equal(text, new BatteryReading { At = Now.AddMinutes(-minutes) }.Age(Now));

    [Fact]
    public void Levels_survive_a_restart_and_a_missing_side()
    {
        var folder = Directory.CreateTempSubdirectory("inzone").FullName;
        var path = Path.Combine(folder, "new", "battery.json");
        var buds = Models.ByKey("buds");
        var memory = new BatteryMemory(path);
        memory.Remember(buds, new HeadsetState { BatteryLeft = 62, BatteryRight = 80, BatteryCase = 30 }, Now);
        memory.Remember(buds, new HeadsetState { BatteryLeft = 61, BatteryCase = 30 }, Now.AddMinutes(5));
        var again = new BatteryMemory(path);
        Assert.Equal((61, Now.AddMinutes(5)), (again.Last(buds, "left").Percent, again.Last(buds, "left").At));
        Assert.Equal((80, Now), (again.Last(buds, "right").Percent, again.Last(buds, "right").At));
        Assert.Null(again.Last(Models.ByKey("h9"), "headset"));
        File.WriteAllText(path, "{ broken");
        Assert.Null(new BatteryMemory(path).Last(buds, "left"));
        Directory.Delete(folder, true);
    }
}

public class FaceTests
{
    [Theory]
    [InlineData(50, "CENTER"), InlineData(0, "GAME 5"), InlineData(100, "CHAT 5"), InlineData(35, "GAME 1.5")]
    public void Balance_reads_like_Hub(int value, string text) => Assert.Equal(text, KeyActions.BalanceText(value));

    [Fact]
    public void Profile_names_cannot_break_the_picture()
    {
        var svg = new KeyFace { Icon = "profile", Label = "A", Value = "<Me & \"you\">", Look = Look.On }.ToSvg();
        System.Xml.Linq.XDocument.Parse(svg);
    }

    [Fact]
    public void Models_are_told_apart()
    {
        Assert.Equal("h9ii", Models.ByName("Headphones (INZONE H9 II)").Key);
        Assert.Equal("h9", Models.ByName("Headphones (INZONE H9)").Key);
        Assert.Equal("h7", Models.ByProduct(0x0E53, 1).Key);
        Assert.Null(Models.ByName("Speakers (Realtek)"));
    }
}
