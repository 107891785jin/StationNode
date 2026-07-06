using System;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 自定义中文显示特性，用于标记枚举字段的中文名称
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public class DisplayNameAttribute : Attribute
    {
        public string Name { get; }
        public DisplayNameAttribute(string name) => Name = name;
    }
}
