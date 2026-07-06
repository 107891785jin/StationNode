﻿﻿﻿﻿namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 流程类型枚举
    /// </summary>
    public enum ProcessType
    {
        [DisplayName("开始")]
        Start,

        [DisplayName("结束")]
        End,

        [DisplayName("检测")]
        Detect,

        [DisplayName("量测模式")]
        MeasurementMode,

        [DisplayName("调试模式")]
        DebuggingMode,

        [DisplayName("复位")]
        Reset
    }
}
