using System.Globalization;
using System.Text;
using Hammock.App.Resources;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>
/// The shown names of node kinds, ports, options and choices (ADR 0044: the graph keeps the kinds' own keys, the panel
/// shows these). Every key the catalogue has has a string; a test checks.
/// </summary>
internal static class NodeText
{
    public static string Kind(string kind) =>
        kind switch
        {
            LookGraph.GroupKind => Strings.Node_group,
            LookGraph.GroupInputKind => Strings.Node_group_input,
            LookGraph.GroupOutputKind => Strings.Node_group_output,
            _ => Find("Node_" + Key(kind)) ?? Wording.Format(Strings.Node_Unknown, kind),
        };

    /// <summary>A node's title: its label, or its kind's name.</summary>
    public static string Title(LookNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Label ?? Kind(node.Kind);
    }

    /// <summary>The family a kind is listed under in Add node: the part of its name before the dot.</summary>
    public static string Family(string kind) => Find("NodeFamily_" + Key(FamilyKey(kind))) ?? FamilyKey(kind);

    public static string FamilyKey(string kind) => kind.Split('.')[0];

    /// <summary>A port's or option's shown name; a group's ports are named by the lead and shown as they are.</summary>
    /// <summary>A built-in recipe's name (<see cref="Evaluation.Looks.BuiltInRecipes"/>).</summary>
    public static string Recipe(string key) => Find("Recipe_" + Key(key)) ?? key;

    public static string Port(string name) => Find("NodePort_" + Key(name)) ?? name;

    public static string Choice(string choice) => Find("NodeChoice_" + Key(choice)) ?? choice;

    public static string Problem(LookProblemKind kind) => Find("NodeProblem_" + kind) ?? kind.ToString();

    public static string Type(PortType type) => Find("NodeType_" + type) ?? type.ToString();

    /// <summary>The resource key for a name: letters and digits only, dots and dashes as underscores.</summary>
    public static string Key(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var key = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                key.Append(c);
            }
            else if (c is '.' or '-')
            {
                key.Append('_');
            }
        }

        return key.ToString();
    }

    public static string? Find(string key) => Strings.ResourceManager.GetString(key, Strings.Culture ?? CultureInfo.CurrentUICulture);
}
