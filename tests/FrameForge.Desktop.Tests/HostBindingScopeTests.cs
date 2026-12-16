using System.Reflection;
using System.Text.RegularExpressions;
using FrameForge.Desktop.ViewModels;

namespace FrameForge.Desktop.Tests;

/// <summary>
/// Vérifie les liaisons de modèle qui visent l'écran (<c>$parent[UserControl]</c>, <c>#Nom</c>) ou la fenêtre
/// (<c>$parent[Window]</c>) : la propriété cible doit exister sur le modèle de vue hôte, sinon le bouton
/// reste mort sans erreur visible (les liaisons compilées sont désactivées dans les vues).
/// </summary>
public sealed partial class HostBindingScopeTests
{
    [Fact]
    public void EveryHostBindingTargetsAnExistingMember()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "brand-assets");
        var hosts = ScreenTypesByView(File.ReadAllText(Path.Combine(root, "MainWindow.axaml")));
        var failures = new List<string>();
        var checkedBindings = 0;
        foreach (var file in Directory.GetFiles(Path.Combine(root, "views"), "*.axaml"))
        {
            var view = Path.GetFileNameWithoutExtension(file);
            var source = File.ReadAllText(file);
            foreach (Match match in HostBinding().Matches(source))
            {
                var kind = match.Groups["kind"].Value;
                var path = match.Groups["path"].Value;
                var host = kind == "Window" ? typeof(MainWindowViewModel) : hosts.GetValueOrDefault(view);
                if (host is null)
                {
                    failures.Add($"{view} : aucun modèle d'écran connu pour {match.Value}.");
                    continue;
                }

                checkedBindings++;
                var missing = FirstMissingSegment(host, path);
                if (missing is not null)
                {
                    failures.Add($"{view} : {match.Value} : « {missing} » n'existe pas sur {host.Name}.");
                }
            }
        }

        Assert.True(checkedBindings > 40, $"Analyse trop pauvre ({checkedBindings} liaisons).");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static Dictionary<string, Type> ScreenTypesByView(string mainWindow)
    {
        var result = new Dictionary<string, Type>();
        foreach (Match match in HostedView().Matches(mainWindow))
        {
            var property = typeof(MainWindowViewModel).GetProperty(match.Groups["property"].Value);
            if (property is not null)
            {
                result[match.Groups["view"].Value] = property.PropertyType;
            }
        }

        return result;
    }

    private static string? FirstMissingSegment(Type type, string path)
    {
        var current = type;
        foreach (var name in path.Split('.'))
        {
            var property = current.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property is null)
            {
                return name;
            }

            current = property.PropertyType;
        }

        return null;
    }

    [GeneratedRegex(@"\{Binding (?:\$parent\[(?<kind>Window|UserControl|ItemsControl)\]|#\w+)\.DataContext\.(?<path>[\w.]+)")]
    private static partial Regex HostBinding();

    [GeneratedRegex(@"<views:(?<view>\w+)\s[^>]*DataContext=""\{Binding (?<property>\w+)\}""")]
    private static partial Regex HostedView();
}
