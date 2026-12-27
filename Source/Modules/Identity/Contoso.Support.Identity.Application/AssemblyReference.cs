using System.Reflection;

namespace Contoso.Support.Identity.Application;

/// <summary>
/// Assembly anchor for reflection-based discovery.
/// </summary>
public static class AssemblyReference
{
    public static readonly Assembly Assembly = typeof(AssemblyReference).Assembly;
    public static readonly string AssemblyName = Assembly.GetName().Name ?? string.Empty;
}
