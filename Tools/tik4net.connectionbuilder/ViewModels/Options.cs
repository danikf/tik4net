namespace tik4net.connectionbuilder.ViewModels;

/// <summary>A choice in a combobox: a value (<c>null</c> for "not in the string") and how it reads.</summary>
public sealed record Option<T>(T Value, string Label, string Description = "")
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>The forms the output is shown in.</summary>
public enum OutputFormat
{
    /// <summary>The connection string as it is.</summary>
    ConnectionString,
    /// <summary>A <c>ConnectionStrings</c> entry of <c>appsettings.json</c>.</summary>
    AppSettingsJson,
    /// <summary>A <c>connectionStrings</c> entry of <c>App.config</c> / <c>Web.config</c>.</summary>
    AppConfig,
    /// <summary>C# that opens the connection.</summary>
    CSharp,
}
