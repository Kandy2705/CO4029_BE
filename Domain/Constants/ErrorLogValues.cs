namespace CO4029_BE.Domain.Constants;

/// <summary>Values of error_log.source.</summary>
public static class ErrorSources
{
    public const string App = "App";
    public const string Api = "Api";
    public const string Assistant = "Assistant";
    public const string Admin = "Admin";

    public static readonly ValueSet Values = new(App, Api, Assistant, Admin);
}

/// <summary>Values of error_log.level.</summary>
public static class ErrorLevels
{
    public const string Warning = "Warning";
    public const string Error = "Error";
    public const string Fatal = "Fatal";

    public static readonly ValueSet Values = new(Warning, Error, Fatal);
}
