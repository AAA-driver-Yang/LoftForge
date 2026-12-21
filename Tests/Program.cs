using LoftForge;

if(args.Length==2 && args[0]=="--validate"){
    if(!LoftForgeApi.TryCompile(File.ReadAllText(args[1]),out var profile,out var error)){
        Console.Error.WriteLine(error);Environment.ExitCode=1;return;
    }
    Console.WriteLine(profile);return;
}
StationLoftTests.Run();
if (args.Length == 1) GameDataTests.Run(args[0]);
