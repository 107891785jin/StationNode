using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.FlowTools.LogElementNode.Extensions
{
    public static class ProcessLogTemplateContentExtension
    {
        public static string ToDisplayName(this ProcessLogTemplateContent content)
        {
            var attribute = typeof(ProcessLogTemplateContent).GetMember(content.ToString())[0]
                .GetCustomAttributes(typeof(DisplayNameAttribute), false)
                .FirstOrDefault() as DisplayNameAttribute;

            return attribute?.Name.ToLanguage() ?? content.ToString();
        }
    }
}
