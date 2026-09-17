using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Extensions
{
    public static class LogTemplateContentExtension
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
