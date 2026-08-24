System.Threading.Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;

string sdkDir = @"E:\Code\Samsun.SGamma.StationNode\SGamma3.0_sdk";
AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
{
    var name = new System.Reflection.AssemblyName(e.Name).Name + ".dll";
    var path = System.IO.Path.Combine(sdkDir, name);
    if (System.IO.File.Exists(path))
        return System.Reflection.Assembly.LoadFrom(path);
    return null;
};

var asm = typeof(Samsun.SGamma.SDK.IDataQueueManager).Assembly;
Type[] types;
try { types = asm.GetTypes(); }
catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
catch (Exception ex) { Console.WriteLine("GetTypes failed: " + ex.Message); return; }

foreach (var t in types.Where(tt => tt != null && tt.Name == "IDataQueueManager").Distinct())
{
    Console.WriteLine("=== " + t.FullName + " ===");
    var methods = new List<string>();
    foreach (var m in t.GetMethods())
    {
        try
        {
            var rt = m.ReturnType.Name;
            var ps = string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name));
            methods.Add(rt + " " + m.Name + "(" + ps + ")");
        }
        catch (Exception ex) { methods.Add("<err> " + m.Name + ": " + ex.Message); }
    }
    foreach (var line in methods) Console.WriteLine(" " + line);
}