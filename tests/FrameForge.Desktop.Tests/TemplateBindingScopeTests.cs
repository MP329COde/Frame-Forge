using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

/// <summary>
/// Les vues désactivent les liaisons compilées : une liaison de modèle qui vise une propriété absente
/// du DataContext de l'élément échoue silencieusement (bouton mort). Ce test analyse statiquement
/// chaque DataTemplate typé et vérifie que chaque chemin de liaison existe sur le type de l'élément.
/// </summary>
public sealed partial class TemplateBindingScopeTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void EveryTemplateBindingResolvesOnTheItemType()
    {
        var failures = new List<string>();
        var checkedBindings = 0;
        var viewsDirectory = Path.Combine(AppContext.BaseDirectory, "brand-assets", "views");
        foreach (var file in Directory.GetFiles(viewsDirectory, "*.axaml"))
        {
            var document = XDocument.Load(file);
            foreach (var template in document.Descendants().Where(e => e.Name.LocalName == "DataTemplate"))
            {
                var typeName = template.Attribute(Xaml + "DataType")?.Value;
                if (typeName is null)
                {
                    continue;
                }

                var itemType = ResolveType(template, typeName);
                if (itemType is null)
                {
                    failures.Add($"{Path.GetFileName(file)} : type de modèle introuvable ({typeName}).");
                    continue;
                }

                foreach (var element in ScopedElements(template))
                {
                    foreach (var attribute in element.Attributes())
                    {
                        var path = ItemScopedPath(attribute.Value);
                        if (path is null)
                        {
                            continue;
                        }

                        checkedBindings++;
                        var missing = FirstMissingSegment(itemType, path);
                        if (missing is not null)
                        {
                            failures.Add($"{Path.GetFileName(file)} : {element.Name.LocalName}.{attribute.Name.LocalName}"
                                + $"=\"{attribute.Value}\" : « {missing} » n'existe pas sur {itemType.Name}.");
                        }
                    }
                }
            }
        }

        Assert.True(checkedBindings > 50, $"Analyse trop pauvre ({checkedBindings} liaisons).");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void UntypedTemplatesDoNotBindCommandsOrEnablement()
    {
        var failures = new List<string>();
        var viewsDirectory = Path.Combine(AppContext.BaseDirectory, "brand-assets", "views");
        foreach (var file in Directory.GetFiles(viewsDirectory, "*.axaml"))
        {
            foreach (var template in XDocument.Load(file).Descendants()
                         .Where(e => e.Name.LocalName == "DataTemplate" && e.Attribute(Xaml + "DataType") is null))
            {
                foreach (var attribute in template.Descendants().SelectMany(e => e.Attributes())
                             .Where(a => a.Name.LocalName is "Command" or "IsEnabled" && ItemScopedPath(a.Value) is not null))
                {
                    failures.Add($"{Path.GetFileName(file)} : {attribute.Name.LocalName}=\"{attribute.Value}\" dans un modèle sans x:DataType.");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Éléments du modèle dont le DataContext est l'élément de liste (hors sous-modèles et DataContext redéfinis).</summary>
    private static IEnumerable<XElement> ScopedElements(XElement template)
    {
        var stack = new Stack<XElement>(template.Elements().Reverse());
        while (stack.Count > 0)
        {
            var element = stack.Pop();
            if (element.Name.LocalName.EndsWith("Template", StringComparison.Ordinal)
                || element.Attribute("DataContext") is not null
                || element.Name.LocalName.Contains('.', StringComparison.Ordinal))
            {
                continue;
            }

            yield return element;
            foreach (var child in element.Elements().Reverse())
            {
                stack.Push(child);
            }
        }
    }

    /// <summary>Chemin d'une liaison résolue sur l'élément courant, ou null si elle vise une autre source.</summary>
    private static string? ItemScopedPath(string value)
    {
        var match = BindingExpression().Match(value);
        if (!match.Success)
        {
            return null;
        }

        var body = match.Groups["body"].Value.Trim();
        if (body.Contains("ElementName", StringComparison.Ordinal) || body.Contains("RelativeSource", StringComparison.Ordinal)
            || body.Contains("Source=", StringComparison.Ordinal) || body.Contains("DataType", StringComparison.Ordinal))
        {
            return null;
        }

        var first = body.Split(',')[0].Trim();
        if (first.StartsWith("Path=", StringComparison.Ordinal))
        {
            first = first[5..];
        }

        if (first.Contains('=', StringComparison.Ordinal) || first.Length == 0 || first == "."
            || first[0] is '$' or '#' or '^' or '!' or '.')
        {
            return null;
        }

        return first;
    }

    private static string? FirstMissingSegment(Type type, string path)
    {
        var current = type;
        foreach (var segment in path.Split('.'))
        {
            var name = segment.Split('[')[0];
            if (name.Length == 0 || name.Contains('(', StringComparison.Ordinal))
            {
                return null;
            }

            var property = FindProperty(current, name);
            if (property is null)
            {
                return name;
            }

            if (segment.Contains('[', StringComparison.Ordinal))
            {
                return null;
            }

            current = property.PropertyType;
        }

        return null;
    }

    private static PropertyInfo? FindProperty(Type type, string name)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
        return type.GetProperty(name, flags)
            ?? type.GetInterfaces().Select(contract => contract.GetProperty(name, flags)).FirstOrDefault(found => found is not null);
    }

    private static Type? ResolveType(XElement context, string typeName)
    {
        if (typeName == "x:String")
        {
            return typeof(string);
        }

        var parts = typeName.Split(':');
        var prefix = parts.Length == 2 ? parts[0] : string.Empty;
        var simpleName = parts[^1];
        var ns = context.GetNamespaceOfPrefix(prefix)?.NamespaceName;
        var clr = ns is null ? null : ClrNamespace().Match(ns);
        if (clr is null || !clr.Success)
        {
            return null;
        }

        var qualified = $"{clr.Groups["ns"].Value}.{simpleName}";
        foreach (var assembly in new[] { typeof(MainWindowViewModel).Assembly, typeof(FrameForge.Core.FrameworkCatalog).Assembly,
                     typeof(FrameForge.Infrastructure.LocalActivityStore).Assembly })
        {
            if (assembly.GetType(qualified) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^\{(?:Binding|CompiledBinding|ReflectionBinding)\s*(?<body>[^}]*)\}$")]
    private static partial Regex BindingExpression();

    [GeneratedRegex(@"^(?:clr-namespace|using):(?<ns>[^;]+)")]
    private static partial Regex ClrNamespace();
}
