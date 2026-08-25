using System;
using System.Linq;
using System.Reflection;

class Program
{
    static void Main()
    {
        string[] keyNames = { "IWorkflowDesigner", "ISGammaMainWin", "IRunner", "WorkflowDesigner", "FlowDesigner" };
        string[] asmNames = { "Samsun.SGamma.SDK", "Samsun.SGamma.FlowTools.Base", "Samsun.SGamma.Common.UI" };
        foreach (var an in asmNames)
        {
            try
            {
                var asm = Assembly.Load(an);
                foreach (var t in asm.GetTypes().Where(t => keyNames.Any(n => t.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)))
                {
                    try { Dump(t); } catch (Exception ex) { Console.WriteLine($"!! dump {t.FullName}: {ex.Message}"); }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"!! load {an}: {ex.Message}");
            }
        }
    }

    static void Dump(Type t)
    {
        Console.WriteLine("=== " + t.Assembly.GetName().Name + " :: " + t.FullName + " ===");
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).OrderBy(m => m.Name))
        {
            var ps = string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name));
            Console.WriteLine($"  M {m.ReturnType.Name} {m.Name}({ps})");
        }
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(p => p.Name))
            Console.WriteLine($"  P {p.PropertyType.Name} {p.Name}");
        foreach (var e in t.GetEvents(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).OrderBy(e => e.Name))
            Console.WriteLine($"  E {e.EventHandlerType?.Name} {e.Name}");
    }
}