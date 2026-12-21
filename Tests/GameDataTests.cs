using System.Text.RegularExpressions;
using LoftForge;

internal static class GameDataTests
{
    internal static void Run(string folder)
    {
        static void Check(bool ok,string why) { if(!ok) throw new InvalidOperationException(why); }
        foreach(var kind in Enum.GetNames<BodyKind>().Concat(new[]{"Clean","Sport"}))
        {
            using var input=File.OpenRead(Path.Combine(folder,"Textures","LF_"+kind+".dds"));
            var header=new byte[128];
            input.ReadExactly(header);
            Check(BitConverter.ToUInt32(header,0)==0x20534444 && BitConverter.ToInt32(header,12)==1024 &&
                BitConverter.ToInt32(header,16)==2048 && BitConverter.ToInt32(header,28)==12 &&
                BitConverter.ToUInt32(header,84)==0x31545844 && input.Length==1398248,
                "Expected a 2048 by 1024 skin for "+kind);
        }
        Console.WriteLine("PASS: five 2048 by 1024 skin atlases");
        var locale=Path.Combine(folder,"Localization");
        string Read(string path) => File.ReadAllText(path);
        static MatchCollection Keys(string text)=>Regex.Matches(text,@"(?m)^\s*(#LOC_LoftForge_\w+)\s*=\s*(.+)$");
        var en=Keys(Read(Path.Combine(locale,"en-us.cfg"))).ToDictionary(m=>m.Groups[1].Value,m=>m.Groups[2].Value.Trim());
        var zh=Keys(Read(Path.Combine(locale,"zh-cn.cfg"))).ToDictionary(m=>m.Groups[1].Value,m=>m.Groups[2].Value.Trim());
        Check(en.Count>30 && en.Keys.ToHashSet().SetEquals(zh.Keys),"EN/ZH localization keys differ.");
        foreach(var k in en.Keys)
        {
            Check(en[k].Length>0 && zh[k].Length>0,"Empty localization: "+k);
            var left=Regex.Matches(en[k],@"<<\d+>>").Select(x=>x.Value).OrderBy(x=>x);
            var right=Regex.Matches(zh[k],@"<<\d+>>").Select(x=>x.Value).OrderBy(x=>x);
            Check(left.SequenceEqual(right),"Localization placeholders differ: "+k);
        }
        foreach(var file in Directory.EnumerateFiles(Path.Combine(folder,"Parts"),"*.cfg",SearchOption.AllDirectories))
            foreach(Match tag in Regex.Matches(Read(file),@"#LOC_LoftForge_\w+"))
                Check(en.ContainsKey(tag.Value),"Undefined part localization: "+tag.Value);

        Check(!Directory.EnumerateFiles(Path.Combine(folder,"Parts"),"*.cfg",SearchOption.AllDirectories)
            .Any(file=>Read(file).Contains("loftForgeP0Probe")),"Obsolete P0 part still present");
        foreach(string cfgPath in Directory.EnumerateFiles(Path.Combine(folder,"Parts"),"*.cfg",SearchOption.AllDirectories))
            Check(Read(cfgPath).Contains("attachRules = 1,0,1,1,0"),"Surface attachment disabled: "+cfgPath);
        string part=Read(Path.Combine(folder,"Parts","Stations","LoftForgeP1.cfg"));
        int Budget(string key)=>int.Parse(Regex.Match(part,@"(?m)^\s*"+key+@"\s*=\s*(\d+)").Groups[1].Value);
        Check(StationLoft.EditLimit(Budget("vertexBudget"),Budget("triangleBudget"))==128,"P1 station budget");
        Check(Budget("collisionBudget")==12,"P1 collision budget");
        string far=Read(Path.Combine(folder,"Compatibility","FAR.cfg"));
        Check(far.Contains("@PART[loftForgeP1StationFuselage]:NEEDS[FerramAerospaceResearch]") &&
              far.Split("%forceUseMeshes = True").Length==4 && far.Contains("@PART[loftForgeOpen]") && far.Contains("@PART[loftForgeTank]") && !far.Contains("loftForgeP0Probe"),"Missing FAR visual mesh patch");
        string cfg=Read(Path.Combine(folder,"Profiles","FuselagePresets.cfg"));
        var presets=Regex.Matches(cfg,@"(?m)^\s*profile\s*=\s*(.+)$");
        Check(presets.Count>=3,"Missing profile presets.");
        foreach(Match m in presets)
        {
            Check(StationLoft.TryDecode(m.Groups[1].Value.Trim(),out var stations),"Invalid bundled profile.");
            Check(StationLoft.Build(stations).Triangles.Length>0,"Preset did not produce geometry.");
        }
        var example=Read(Path.Combine(folder,"../../docs/example.json"));
        Check(LoftForgeApi.TryCompile(example,out var encoded,out var why),"API example "+why);
        Check(LoftForgeApi.TryExport(encoded,out var exported) &&
            LoftForgeApi.TryCompile(exported,out var again,out _) && again==encoded,"API roundtrip");
        foreach(var bad in new[]{"{}",example+"!",example.Replace("loftforge/1","loftforge/2"),
            example.Replace("\"width\"","\"w\""),example.Replace("\"width\"","\"width\":1,\"width\""),
            example.Replace("-3","1"),example.Replace("0.55","1e500"),example.Replace("p2222","p9222")})
            Check(!LoftForgeApi.TryCompile(bad,out var rejected,out _) && rejected=="","API accepted invalid data");
        Console.WriteLine("PASS: JSON v1 compile, polygon roundtrip and invalid input rejection");
        string rf=Read(Path.Combine(folder,"Compatibility","RealFuels.cfg"));
        Check(rf.Contains("@PART[loftForgeTank]:HAS[!MODULE[ModuleFuelTanks]]:NEEDS[RealFuels]") &&
            rf.Contains("!RESOURCE[LiquidFuel]") && rf.Contains("name = ModuleFuelTanks"),"RF tank ownership");
        foreach(string label in new[]{"MirrorX","MirrorZ","Paint","Bezier","Clean","Sport","ManagedTank","SwitchFuel"})
            Check(en.ContainsKey("#LOC_LoftForge_"+label),"Missing UI label "+label);
        foreach(string label in new[]{"ToolScale","ToolTilt","ToolPosition","ToolSection","ToolRotation"})
            Check(en.ContainsKey("#LOC_LoftForge_"+label) && en.ContainsKey("#LOC_LoftForge_"+label+"Hint"),
                "Missing hangar tool or hint "+label);
        var fixture=presets.Cast<Match>().Single(m=>m.Groups[1].Value.StartsWith("v2|"));
        Check(StationLoft.TryDecode(fixture.Groups[1].Value.Trim(),out var cabin),"Offset fixture");
        StationLoftTests.CheckPlot(cabin);
        foreach(Match tag in Regex.Matches(cfg,@"#LOC_LoftForge_\w+"))
            Check(en.ContainsKey(tag.Value),"Undefined preset localization: "+tag.Value);
        Console.WriteLine($"PASS: {en.Count} synchronized EN/ZH locale entries and {presets.Count} buildable CFG presets");
    }
}
