using System.Security.Cryptography; using System.Text; using Mono.Cecil; using Mono.Cecil.Cil;
// check <plugin.dll> <dummyDir>          : every game/Unity method used must exist natively; no writes to game types
// hash  <GameAssembly.dll> <coreDir>     : same hash BepInEx computes, so it accepts the pre-generated interop
if (args[0] == "hash") {
  using var md5 = MD5.Create();
  var b = File.ReadAllBytes(args[1]); md5.TransformBlock(b, 0, b.Length, b, 0);
  foreach (var n in new[] { "Il2CppInterop.Generator", "Cpp2IL.Core" }) {
    var v = Encoding.UTF8.GetBytes(System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(args[2], n + ".dll")).Version!.ToString());
    md5.TransformBlock(v, 0, v.Length, v, 0); }
  md5.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
  Console.Write(BepInEx.Utility.ByteArrayToString(md5.Hash)); return 0;
}
var native = new Dictionary<string, TypeDefinition>();
foreach (var f in Directory.GetFiles(args[2], "*.dll")) foreach (var t in ModuleDefinition.ReadModule(f).GetTypes()) native.TryAdd(t.FullName, t);
// game methods verified by disassembly to only calculate, without changing anything
var pure = new HashSet<string> { "LandData.GetDayTypeForDay", "LandData.GetSeasonForDay" };
// the approved exception to rule 1: only UnlimitedGold may set these and patch these
bool GoldWrite(string call, TypeDefinition t, MethodDefinition m) => Gold(t) && (call == "Wallet.set_TotalCapacity" ? m.Name == "SetCapacity" : call == "Wallet.set_Coins" && InSail(t));
// the second approved exception: only TimeSkip.Advance may move the clock
bool ClockWrite(string call, TypeDefinition t, MethodDefinition m) => call == "Director.AdvanceTime" && t.FullName == "WorkerCounter.TimeSkip" && m.Name == "Advance";
bool InSail(TypeDefinition t) { for (; t != null; t = t.DeclaringType) if (t.FullName == "WorkerCounter.UnlimitedGold/Sail") return true; return false; }
// no file access, no hidden ways around the rules below
bool Forbidden(MethodReference r) { var d = r.DeclaringType.FullName;
  if (d.Contains("System.Reflection.") && r.Name.StartsWith("get_")) return false; // only reads names
  return d.StartsWith("System.IO.") || d.StartsWith("Il2CppSystem.IO.") || d.StartsWith("System.Reflection.") || d.StartsWith("Il2CppSystem.Reflection.") || d.StartsWith("System.Net.") || d.StartsWith("System.Diagnostics.Process")
    || d == "System.Runtime.InteropServices.Marshal" || d == "System.Activator" || d == "System.Type" && r.Name == "InvokeMember"
    || d.StartsWith("HarmonyLib.") && r.Name is "Patch" && !d.EndsWith("PatchClassProcessor") || r.Name == "PatchAll" || d.Contains("MonoMod") || d.Contains("Detour")
    || d == "Il2CppInterop.Runtime.IL2CPP" || d.EndsWith("UnityEngine.PlayerPrefs")
    || d.StartsWith("Il2CppSystem.Collections") && !(r.Name.StartsWith("get_") || r.Name is "CopyTo" or "MoveNext" or "GetEnumerator"); }
var goldPatches = new HashSet<string> { "Wallet.Awake", "Player.CoinFellFromBag", "CurrencyBag.AddCurrency", "CampaignSaveData.PopulateCarryForward" };
bool Gold(TypeDefinition t) { for (; t != null; t = t.DeclaringType) if (t.FullName == "WorkerCounter.UnlimitedGold") return true; return false; }
int bad = 0;
foreach (var t in ModuleDefinition.ReadModule(args[1]).GetTypes()) foreach (var a in t.CustomAttributes.Concat(t.Methods.SelectMany(m => m.CustomAttributes)).Where(a => a.AttributeType.Name.StartsWith("Harmony"))) {
  // the third approved exception: only the attack size, one exact overload
  if (t.FullName == "WorkerCounter.GreedStrength/AttackSize" && a.ConstructorArguments.Count == 3 && ((TypeReference)a.ConstructorArguments[0].Value).Name == "EnemyManager" && (string)a.ConstructorArguments[1].Value == "GetEnemies"
    && string.Join(",", ((CustomAttributeArgument[])a.ConstructorArguments[2].Value).Select(x => ((TypeReference)x.Value).Name)) == "Wave,Int32,Int32,Int32,Boolean" && native["EnemyManager"].Methods.Count(x => x.Name == "GetEnemies" && x.Parameters.Count == 5) == 1
    && t.Methods.Single(x => x.Name == "Prefix").Parameters.Where(x => x.ParameterType.IsByReference).Select(x => x.Name).SequenceEqual(new[] { "targetDay" }) && !t.Methods.Any(x => x.Name is "Postfix" or "Transpiler" or "Finalizer") && t.Methods.Single(x => x.Name == "Prefix").ReturnType.FullName == "System.Void") { Console.WriteLine("patch   EnemyManager.GetEnemies (targetDay only)"); continue; }
  var target = a.ConstructorArguments.Count == 2 ? ((TypeReference)a.ConstructorArguments[0].Value).Name + "." + a.ConstructorArguments[1].Value : "?";
  bool ok = Gold(t) && goldPatches.Contains(target) && native.TryGetValue(((TypeReference)a.ConstructorArguments[0].Value).FullName, out var nt) && nt.Methods.Count(x => x.Name == target.Split('.')[1]) == 1;
  if (!ok) bad++; Console.WriteLine($"{(ok ? "patch  " : "PATCH NOT ALLOWED")} {target}"); }
var seen = new HashSet<string>();
foreach (var t in ModuleDefinition.ReadModule(args[1]).GetTypes()) foreach (var m in t.Methods.Where(m => m.HasBody)) foreach (var i in m.Body.Instructions) {
  if (i.Operand is MethodReference f && Forbidden(f)) { bad++; Console.WriteLine("FORBIDDEN " + f.FullName + " in " + t.FullName + "." + m.Name); }
  if (i.Operand is not MethodReference r || r.DeclaringType.Scope is not AssemblyNameReference s) continue;
  var dt = r.DeclaringType.GetElementType().FullName; if (dt.StartsWith("Il2CppInterop") || dt.StartsWith("BepInEx")) continue;
  if (dt.StartsWith("Il2CppSystem")) dt = dt[6..]; else if (!File.Exists(Path.Combine(args[2], s.Name + ".dll")) || s.Name.StartsWith("System") || s.Name == "netstandard" || s.Name == "mscorlib") continue;
  if (r.Name == ".ctor" && r.Parameters.Count == 1 && r.Parameters[0].ParameterType.FullName == "System.IntPtr") continue; // wrapper-only ctor
  if (dt is "UnityEngine.Events.UnityAction" or "UnityEngine.Canvas/WillRenderCanvases" && r.Name == "op_Implicit") continue; // interop: turns our own method into a click handler
  if (!seen.Add((Gold(t) || s.Name.Contains("Assembly-CSharp") ? t.FullName + m.Name : "") + r.FullName)) continue;
  if (dt == "System.Object" && r.Name == "GetIl2CppType") r = new MethodReference("GetType", r.ReturnType, r.DeclaringType); // interop renames Object.GetType
  bool ok = native.TryGetValue(dt, out var nt) && (nt.Methods.Any(x => x.Name == r.Name && x.Parameters.Count == r.Parameters.Count)
     || (r.Name.Length > 4 && nt.Fields.Any(x => x.Name == r.Name[4..])));
  if (s.Name.Contains("Assembly-CSharp") && !r.Name.StartsWith("get_") && !pure.Contains(r.DeclaringType.Name + "." + r.Name) && !GoldWrite(r.DeclaringType.Name + "." + r.Name, t, m) && !ClockWrite(r.DeclaringType.Name + "." + r.Name, t, m)) { ok = false; Console.Write("NOT READ-ONLY: "); }
  if (s.Name.Contains("Rewired") && !(r.Name.StartsWith("get_") || r.Name is "GetButtonDown" or "GetAxis")) { ok = false; Console.Write("INPUT MAY ONLY BE READ: "); }
  if (!ok) bad++;
  Console.WriteLine($"{(ok ? "ok     " : "MISSING")} {dt}.{r.Name}/{r.Parameters.Count}"); }
Console.WriteLine(bad == 0 ? "ALL PRESENT" : $"{bad} MISSING"); return bad;
