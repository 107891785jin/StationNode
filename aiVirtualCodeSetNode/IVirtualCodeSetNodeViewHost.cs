using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Collections.Generic;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 设置全局变量节点属性面板宿主接口
    /// </summary>
    public interface IVirtualCodeSetNodeViewHost
    {
        /// <summary>
        /// 选择节点输出变量（左列）
        /// </summary>
        /// <param name="inputIndex"> 输入索引 </param>
        /// <param name="display"> 显示名称 </param>
        /// <param name="id"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        bool TrySelectNodeOutput(int inputIndex, out string display, out string id);

        /// <summary>
        /// 选择目标变量（右列，支持全局变量与系统变量）
        /// </summary>
        /// <param name="display"> 显示名称 </param>
        /// <param name="id"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        bool TrySelectVariable(out EnumVariableType variableType, out string display, out string id);

        /// <summary>
        /// 获取 DeviceReadElementNode 节点的输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        IEnumerable<VirtualCodeMappingData> CollectDeviceReadOutputs();

        /// <summary>
        /// 获取 ImageCaptureSetting 节点的 id_ 前缀输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        IEnumerable<VirtualCodeMappingData> CollectImageCaptureOutputs();

        /// <summary>
        /// 自动匹配全局变量中 [工位x]虚拟码x 的项，按虚拟码序号排序
        /// </summary>
        /// <returns> 排序后的全局变量定义集合 </returns>
        IEnumerable<VariableDefine> AutoMatchGlobalVariables();

        /// <summary>
        /// 保存当前界面快照
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        void SaveSnapshot(WinVirtualCodeSetNodeVM snapshot);

        /// <summary>
        /// 测试当前界面快照
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        /// <returns> 是否执行成功 </returns>
        bool TestSnapshot(WinVirtualCodeSetNodeVM snapshot);

    }
}
