using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Application.Stations.Variables
{
    /// <summary>
    /// 工位变量补齐服务：根据工位配置生成期望的全局变量集合并补齐缺失项。
    /// </summary>
    internal interface IStationVariableProvisioner
    {
        /// <summary>执行变量补齐，返回新增的变量数量</summary>
        int Apply(IReadOnlyList<StationConfig> stations);
    }

    /// <summary>
    /// 变量补齐默认实现：由 <see cref="StationProvisioningService"/> 编排持有。
    /// </summary>
    internal sealed class StationVariableProvisioner : IStationVariableProvisioner
    {
        private static readonly Regex ConstantVariablePattern = new(@"^常量(\d+)$", RegexOptions.Compiled);
        private static readonly Regex VirtualCodeVariablePattern = new(@"\]虚拟码(\d+)$", RegexOptions.Compiled);
        private static readonly Regex GradeAddressVariablePattern = new(@"\]分档信号地址(\d+)$", RegexOptions.Compiled);

        /// <inheritdoc/>
        public int Apply(IReadOnlyList<StationConfig> stations)
        {
            var globalVariableManager = SdkServices.GlobalVariableManager;
            if (globalVariableManager == null)
                return 0;

            var existing = globalVariableManager.GlobalVariableDefines?.ToList() ?? new List<VariableDefine>();
            var existingNameSet = new HashSet<string>();
            foreach (var vd in existing)
            {
                if (!string.IsNullOrWhiteSpace(vd?.Name))
                    existingNameSet.Add(vd.Name);
            }

            var expectedVariables = GenerateExpectedVariables(stations);

            int added = 0;
            var finalList = new List<VariableDefine>(existing);
            foreach (var ev in expectedVariables)
            {
                if (existingNameSet.Contains(ev.Name))
                    continue;

                finalList.Add(CreateVariableDefine(ev.Name, ev.StationIndex, ev.ProductCount, ev.AddressBase));
                existingNameSet.Add(ev.Name);
                added++;
            }

            globalVariableManager.SetGlobalVariables(finalList.ToArray());
            return added;
        }

        private struct ExpectedVariable
        {
            public string Name;
            public int StationIndex;
            public int ProductCount;
            public int AddressBase;
        }

        private static List<ExpectedVariable> GenerateExpectedVariables(IReadOnlyList<StationConfig> stations)
        {
            var list = new List<ExpectedVariable>();

            for (int i = 0; i <= 5; i++)
                list.Add(new ExpectedVariable { Name = $"常量{i}", StationIndex = -1, ProductCount = 0, AddressBase = 0 });

            int addressBase = 0;
            for (int s = 0; s < stations.Count; s++)
            {
                var station = stations[s];
                int productCount = station.ProductCount;
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]开始信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]结束信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]完成信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station.Name}]分档信号地址{i}", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station.Name}]虚拟码{i}", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]流程状态", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });

                addressBase += 3 + productCount;
            }

            return list;
        }

        private static VariableDefine CreateVariableDefine(string name, int stationIndex, int productCount, int addressBase)
        {
            VariableDefine vd;

            var constMatch = ConstantVariablePattern.Match(name);
            if (constMatch.Success)
            {
                int n = int.Parse(constMatch.Groups[1].Value);
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(n);
                vd.IsPersistence = false;
                return vd;
            }

            var virtualCodeMatch = VirtualCodeVariablePattern.Match(name);
            if (virtualCodeMatch.Success)
            {
                int n = int.Parse(virtualCodeMatch.Groups[1].Value);
                vd = new VariableDefine(name, EnumVariableType.Text);
                vd.DefaultValue = new SwTextVariableValue($"-{n}");
                vd.IsPersistence = false;
                return vd;
            }

            int localIndex = -1;

            if (name.EndsWith("开始信号地址"))
                localIndex = 0;
            else if (name.EndsWith("结束信号地址"))
                localIndex = 1;
            else if (name.EndsWith("完成信号地址"))
                localIndex = 2;
            else
            {
                var gradeMatch = GradeAddressVariablePattern.Match(name);
                if (gradeMatch.Success)
                    localIndex = 2 + int.Parse(gradeMatch.Groups[1].Value);
            }

            if (localIndex >= 0 && stationIndex >= 0)
            {
                int globalIndex = addressBase + localIndex;
                int address = 1000 + 2 * globalIndex;
                vd = new VariableDefine(name, EnumVariableType.Text);
                vd.DefaultValue = new SwTextVariableValue($"{address}");
                vd.IsPersistence = false;
                return vd;
            }

            if (name.EndsWith("状态"))
            {
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(0);
                vd.IsPersistence = false;
                return vd;
            }

            vd = new VariableDefine(name, EnumVariableType.Text);
            vd.DefaultValue = new SwTextVariableValue(string.Empty);
            vd.IsPersistence = false;
            return vd;
        }
    }
}