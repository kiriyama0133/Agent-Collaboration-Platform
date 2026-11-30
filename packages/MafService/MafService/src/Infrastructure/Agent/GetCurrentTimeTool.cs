using System.ComponentModel;
using System.Globalization;
using MafService.Application.Agent;
using Microsoft.Extensions.AI;

namespace MafService.Infrastructure.Agent;

/// <summary>真实可用的示例工具：模型需要「现在几点/今天几号」时调用它，链路不依赖任何外部服务.</summary>
public sealed class GetCurrentTimeTool : IChatTool
{
    public GetCurrentTimeTool()
    {
        Definition = AIFunctionFactory.Create(
            typeof(GetCurrentTimeTool).GetMethod(nameof(GetCurrentTime))!,
            this);
    }

    public AIFunction Definition { get; }

    [Description("Get the current date and time. Call this whenever the answer depends on today's date or the current clock time.")]
    public string GetCurrentTime(
        [Description("IANA time zone id such as Asia/Shanghai or Europe/Berlin. Defaults to the server time zone.")]
        string? timeZone = null)
    {
        var now = DateTimeOffset.Now;

        if (!string.IsNullOrWhiteSpace(timeZone))
        {
            try
            {
                now = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(timeZone));
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return $"Unknown time zone '{timeZone}'. Server local time is {Format(now)}.";
            }
        }

        return Format(now);
    }

    private static string Format(DateTimeOffset value)
        => value.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
}
