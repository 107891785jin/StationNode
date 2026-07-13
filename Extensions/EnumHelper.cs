using Samsun.SGamma.FlowTools.LogElementNode.Models;
using System;
using System.Linq;
using System.Reflection;

namespace Samsun.SGamma.FlowTools.LogElementNode.Extensions
{
    /// <summary>
    /// 枚举辅助扩展方法
    /// </summary>
    public static class EnumHelper
    {
        /// <summary>
        /// 获取枚举字段的中文名称
        /// </summary>
        /// <param name="enumVal">枚举值</param>
        /// <returns>中文名称，若未标记则返回枚举名</returns>
        public static string GetChineseName(this Enum enumVal)
        {
            var field = enumVal.GetType().GetField(enumVal.ToString());
            var attr = field?.GetCustomAttributes(typeof(DisplayNameAttribute), false)
                            .FirstOrDefault() as DisplayNameAttribute;
            return attr?.Name ?? enumVal.ToString();

        }
    }
}
