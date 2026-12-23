using System.Diagnostics;
using AssetRipper.Primitives;
using Cpp2IL.Core; using Cpp2IL.Core.Api; using Cpp2IL.Core.OutputFormats; using Cpp2IL.Core.ProcessingLayers;
using Il2CppInterop.Common; using Il2CppInterop.Generator; using Il2CppInterop.Generator.Runners;
using Microsoft.Extensions.Logging;
// args: GameAssembly metadata unityLibs interopOut [dummyOut|-] [unityVersion]   (game files are only read)
// Runs on the player's own PC (the installer) or in build.ps1: nothing generated from the game is ever published.
var sw = Stopwatch.StartNew();
Cpp2IL.Core.Logging.Logger.WarningLog += (m, s) => Console.Write($"W[{s}] {m}");
Cpp2IL.Core.Logging.Logger.ErrorLog += (m, s) => Console.Write($"E[{s}] {m}");
Cpp2IL.Core.Api.InstructionSetRegistry.RegisterInstructionSet<Cpp2IL.Core.InstructionSets.X86InstructionSet>(LibCpp2IL.DefaultInstructionSets.X86_64);
LibCpp2IL.LibCpp2IlBinaryRegistry.RegisterBuiltInBinarySupport();
var unityVersion = args.Length > 5 && args[5].Length > 0 ? args[5] : "6000.3.8f1";
Cpp2IlApi.InitializeLibCpp2Il(args[0], args[1], UnityVersion.Parse(unityVersion), false);
Console.WriteLine($"loaded {sw.Elapsed}");
var layers = new List<Cpp2IlProcessingLayer> { new AttributeInjectorProcessingLayer() };
foreach (var l in layers) l.PreProcess(Cpp2IlApi.CurrentAppContext, layers);
foreach (var l in layers) l.Process(Cpp2IlApi.CurrentAppContext);
int dropped = 0; foreach (var t in Cpp2IlApi.CurrentAppContext.AllTypes) dropped += t.Properties.RemoveAll(p => p.Getter == null && p.Setter == null);
Console.WriteLine($"dropped {dropped} accessor-less properties");
var asms = new AsmResolverDllOutputFormatDefault().BuildAssemblies(Cpp2IlApi.CurrentAppContext);
Console.WriteLine($"dummies {asms.Count} {sw.Elapsed}");
if (args.Length > 4 && args[4] != "-") foreach (var a in asms) a.Write(Path.Combine(args[4], a.Name + ".dll"));
using var lf = LoggerFactory.Create(b => b.AddConsole().SetMinimumLevel(LogLevel.Information));
Il2CppInteropGenerator.Create(new GeneratorOptions { GameAssemblyPath = args[0], Source = asms, OutputDir = args[3], UnityBaseLibsDir = args[2] })
  .AddLogger(lf.CreateLogger("gen")).AddInteropAssemblyGenerator().Run();
// The same hash BepInEx computes; with it BepInEx accepts these files and does not try (and crash) to generate its own.
using (var md5 = System.Security.Cryptography.MD5.Create())
{
    var b = File.ReadAllBytes(args[0]); md5.TransformBlock(b, 0, b.Length, b, 0);
    foreach (var asm in new[] { typeof(Il2CppInteropGenerator).Assembly, typeof(Cpp2IlApi).Assembly })
    { var v = System.Text.Encoding.UTF8.GetBytes(asm.GetName().Version!.ToString()); md5.TransformBlock(v, 0, v.Length, v, 0); }
    md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
    File.WriteAllText(Path.Combine(args[3], "assembly-hash.txt"), Convert.ToHexString(md5.Hash!).ToLowerInvariant());
}
Console.WriteLine($"done {sw.Elapsed}");
