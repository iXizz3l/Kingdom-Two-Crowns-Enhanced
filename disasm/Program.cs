// Read-only research helper: annotated disassembly of game methods. args: GameAssembly metadata Type.Method ...
using AssetRipper.Primitives; using Cpp2IL.Core; using Cpp2IL.Core.Model.Contexts; using Iced.Intel; using LibCpp2IL;
Cpp2IL.Core.Api.InstructionSetRegistry.RegisterInstructionSet<Cpp2IL.Core.InstructionSets.X86InstructionSet>(DefaultInstructionSets.X86_64);
LibCpp2IlBinaryRegistry.RegisterBuiltInBinarySupport();
Cpp2IlApi.InitializeLibCpp2Il(args[0], args[1], UnityVersion.Parse("6000.3.8f1"), false);
var app = Cpp2IlApi.CurrentAppContext!; var types = app.AllTypes.ToList();
var byAddr = new Dictionary<ulong, string>();
foreach (var t in types) foreach (var m in t.Methods) if (m.UnderlyingPointer != 0) byAddr.TryAdd(m.UnderlyingPointer, t.Name + "." + m.Name);
var offs = new Dictionary<string, Dictionary<int, string>>();
Dictionary<int, string> Off(TypeAnalysisContext? t) { var d = new Dictionary<int, string>(); for (; t != null; t = t.BaseType) foreach (var f in t.Fields) if (!f.IsStatic) d.TryAdd(f.Offset, t.Name + "." + f.Name); return d; }
var interesting = new[] { "Steed", "Player", "SteedAbility", "RulerAbility", "ItemOfPower", "EnemyManager", "LokiPuzzle", "Crown", "Wallet", "CurrencyBag", "BagCurrency", "Director" }.ToDictionary(n => n, n => Off(types.First(t => t.Name == n && t.Namespace == "")));
if (args[2] == "callers") { // callers <hexaddr>...: which methods call this address
  var sorted = byAddr.Keys.OrderBy(x => x).ToArray(); var all = app.Binary.GetRawBinaryContent().ToArray();
  foreach (var a in args.Skip(3)) { var target = Convert.ToUInt64(a, 16); Console.WriteLine("callers of " + a); var lo = (long)app.Binary.MapVirtualAddressToRaw(sorted[0]); var delta = sorted[0] - (ulong)lo; var hi = (long)app.Binary.MapVirtualAddressToRaw(sorted[^1]);
    var found = new SortedSet<string>(); for (var k = lo; k < hi; k++) if (all[k] is 0xE8 or 0xE9) { var va = (ulong)k + delta; if (va + 5 + (ulong)(long)BitConverter.ToInt32(all, (int)k + 1) == target) { var ix = Array.BinarySearch(sorted, va); if (ix < 0) ix = ~ix - 1; found.Add(byAddr[sorted[ix]]); } }
    Console.WriteLine("  " + string.Join("\n  ", found)); } return; }
if (args[2] == "around") { // around <hexaddr> <before> <after>: the named calls around every call to this address
  var target = Convert.ToUInt64(args[3], 16); var all = app.Binary.GetRawBinaryContent().ToArray(); var first = byAddr.Keys.Min(); var lo = (long)app.Binary.MapVirtualAddressToRaw(first); var delta = first - (ulong)lo; var hi = (long)app.Binary.MapVirtualAddressToRaw(byAddr.Keys.Max());
  ulong T(long k) => (ulong)k + delta + 5 + (ulong)(long)BitConverter.ToInt32(all, (int)k + 1);
  for (var k = lo; k < hi; k++) if (all[k] == 0xE8 && T(k) == target) { Console.WriteLine($"--- call at {(ulong)k + delta:x}");
    for (var j = k - int.Parse(args[4]); j < k + int.Parse(args[5]); j++) if (all[j] == 0xE8 && byAddr.TryGetValue(T(j), out var n)) Console.WriteLine($"{(j == k ? ">>" : "  ")} {(ulong)j + delta:x} {n}"); } return; }
foreach (var spec in args.Skip(2)) {
  var i = spec.LastIndexOf('.'); var tn = spec[..i]; var mn = spec[(i + 1)..];
  foreach (var t in types.Where(t => tn.EndsWith('*') ? t.Name.StartsWith(tn[..^1]) : t.Name == tn)) { var own = Off(t);
    foreach (var m in t.Methods.Where(m => m.Name == mn && m.UnderlyingPointer != 0)) {
      Console.WriteLine($"\n=== {t.FullName}.{m.Name}");
      var bytes = m.RawBytes.ToArray(); var dec = Decoder.Create(64, new ByteArrayCodeReader(bytes)); dec.IP = m.UnderlyingPointer; var end = dec.IP + (ulong)bytes.Length;
      while (dec.IP < end) { dec.Decode(out var ins); if (ins.Mnemonic is Mnemonic.Int3 or Mnemonic.Nop) continue; var note = "";
        if (ins.IsCallNear || ins.IsJmpNear) byAddr.TryGetValue(ins.NearBranchTarget, out note!);
        if (ins.IsIPRelativeMemoryOperand && ins.ToString().Contains("ss")) { try { var raw = app.Binary.MapVirtualAddressToRaw(ins.IPRelativeMemoryAddress); var b = app.Binary.GetRawBinaryContent(); note = "const " + BitConverter.ToSingle(b.Slice((int)raw, 4)); } catch { } }
        else if (ins.MemoryBase is not (Register.None or Register.RSP or Register.RIP) && ins.MemoryDisplacement64 is > 15 and < 5000) { var o = (int)ins.MemoryDisplacement64;
          var c = new List<string>(); if (own.TryGetValue(o, out var f)) c.Add(f); foreach (var d in interesting.Values) if (d.TryGetValue(o, out var g) && !c.Contains(g)) c.Add(g); note = string.Join(" | ", c); }
        if (ins.Mnemonic is Mnemonic.Mov && note == "" && !ins.HasMemory() && Environment.GetEnvironmentVariable("ALLMOV") == null) continue;
        Console.WriteLine($"{ins.IP & 0xffffff:x6} {ins,-58} {note}"); } } } }
static class X { public static bool HasMemory(this Instruction i) => i.MemoryBase != Register.None || i.MemoryDisplacement64 != 0; }
