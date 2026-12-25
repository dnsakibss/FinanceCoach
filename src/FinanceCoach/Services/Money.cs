using System.Globalization;

namespace FinanceCoach.Services;

/// <summary>Formats amounts using the "Money" section of appsettings.json.</summary>
public class Money(IConfiguration config)
{
    public string Symbol { get; } = config["Money:Symbol"] ?? "৳";

    private readonly NumberFormatInfo _format = new()
    {
        // Lakh grouping: 1,23,456
        NumberGroupSizes = config.GetValue("Money:LakhGrouping", true) ? [3, 2] : [3],
    };

    public string Format(decimal value)
    {
        var rounded = Math.Round(value, 0, MidpointRounding.AwayFromZero);
        return (rounded < 0 ? "−" : "") + Symbol + Math.Abs(rounded).ToString("N0", _format);
    }

    public string Exact(decimal value) => (value < 0 ? "−" : "") + Symbol + Math.Abs(value).ToString("N2", _format);
}
