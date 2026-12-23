using Mono.Cecil;
foreach (var f in Directory.GetFiles(args[0], "Assembly-CSharp*.dll").Append(Path.Combine(args[0],"Haglet-Assembly-CSharp-02.dll")).Where(File.Exists)) {
 var m = ModuleDefinition.ReadModule(f);
 foreach (var t in m.GetTypes()) {
  if (t.Name.Contains("<")) continue;
  Console.WriteLine($"\n## {t.FullName} : {t.BaseType?.Name} [{m.Name}]");
  foreach (var x in t.Fields) Console.WriteLine($"  {t.FullName}  F {(x.IsStatic?"static ":"")}{x.FieldType.Name}{G(x.FieldType)} {x.Name}{(x.HasConstant?" = "+x.Constant:"")}");
  foreach (var x in t.Methods) Console.WriteLine($"  {t.FullName}  M {(x.IsStatic?"static ":"")}{x.ReturnType.Name}{G(x.ReturnType)} {x.Name}({string.Join(", ", x.Parameters.Select(p=>p.ParameterType.Name+G(p.ParameterType)+" "+p.Name))})");
 }}
static string G(TypeReference t) => t is GenericInstanceType g ? "<"+string.Join(",",g.GenericArguments.Select(a=>a.Name))+">" : "";
if (args.Length > 1) foreach (var spec in args.Skip(1)) { var p = spec.Split(':');
  var t = ModuleDefinition.ReadModule(Path.Combine(args[0], p[0] + ".dll")).GetTypes().First(x => x.FullName == p[1]);
  foreach (var x in t.Methods.Where(x => p[2].Split(',').Contains(x.Name))) Console.WriteLine($"@@ {t.Name}.{x.Name}({string.Join(", ", x.Parameters.Select(q => q.ParameterType.Name))}) static={x.IsStatic}"); }
