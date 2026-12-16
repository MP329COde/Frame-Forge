using System.Xml;
using System.Xml.Linq;

namespace FrameForge.Core;

internal static class SourceLinkCompatibility
{
    private const string Target = """
          <Target Name="FrameForgeGuardSha256SourceLink" AfterTargets="InitializeSourceControlInformation"
                  Condition="'$(NETCoreSdkVersion)' == '10.0.404' and '$(FrameForgeAllowSha256SourceLink)' != 'true'">
            <ItemGroup>
              <_FrameForgeSha256SourceRoot Include="@(SourceRoot)"
                  Condition="$([System.Text.RegularExpressions.Regex]::IsMatch('%(SourceRoot.RevisionId)', '^[0-9a-fA-F]{64}$'))" />
            </ItemGroup>
            <PropertyGroup Condition="'@(_FrameForgeSha256SourceRoot)' != '' and '$(EnableSourceLink)' == 'true'">
              <EnableSourceLink>false</EnableSourceLink>
              <_FrameForgeSourceLinkDisabled>true</_FrameForgeSourceLinkDisabled>
            </PropertyGroup>
            <Message Importance="high" Condition="'$(_FrameForgeSourceLinkDisabled)' == 'true'"
                     Text="FrameForge : SourceLink est désactivé pour cette compilation : le SDK .NET 10.0.404 ne prend pas en charge les révisions Git SHA-256. Les métadonnées Git restent disponibles." />
          </Target>
        """;

    public static string DefaultBuildTargets => $"<Project>\n{Target}\n</Project>\n";

    public static string AddToBuildTargets(string content)
    {
        using var reader = XmlReader.Create(new StringReader(content), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });
        var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        var root = document.Root;
        if (root is null || root.Name.LocalName != "Project"
            || root.Elements().Any(element => element.Name.LocalName == "Target"
                && (string?)element.Attribute("Name") == "FrameForgeGuardSha256SourceLink"))
        {
            throw new InvalidOperationException("Les cibles MSBuild du module ne peuvent pas être combinées avec la compatibilité SourceLink.");
        }

        var target = XElement.Parse(Target, LoadOptions.PreserveWhitespace);
        foreach (var element in target.DescendantsAndSelf())
        {
            element.Name = root.Name.Namespace + element.Name.LocalName;
        }

        root.Add(new XText("\n  "), target, new XText("\n"));
        return document.ToString(SaveOptions.DisableFormatting) + "\n";
    }
}
