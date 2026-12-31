using System.Globalization;
using IconReplacer.Core;

namespace IconReplacer.AppModel;

/// <summary>One Explorer request: the selected folders and shortcuts, and where the menu was.</summary>
public sealed record ChangeIconRequest(
    IReadOnlyList<TargetItem> Targets,
    IReadOnlyList<IconReplacerError> Rejected,
    int? PointerX,
    int? PointerY)
{
    public const string VerbName = "change-icon";
    public const string TargetOption = "--target";
    public const string TargetKindOption = "--target-kind";
    public const string PointerOption = "--at";

    public static OperationResult<ChangeIconRequest> Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 ||
            !string.Equals(arguments[0], VerbName, StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("The launch verb is not supported.");
        }

        var selection = new List<ShellSelectionItem>();
        int? x = null;
        int? y = null;
        for (var index = 1; index < arguments.Count; index += 2)
        {
            if (index + 1 >= arguments.Count)
            {
                return Invalid("The launch argument has no value.", arguments[index]);
            }

            var value = arguments[index + 1];
            switch (arguments[index].ToLowerInvariant())
            {
                case TargetOption:
                    selection.Add(new ShellSelectionItem(value));
                    break;
                case TargetKindOption when selection.Count > 0 && value is "folder" or "shortcut":
                    selection[^1] = selection[^1] with { IsDirectory = value == "folder" };
                    break;
                case PointerOption when TryParsePoint(value, out var point):
                    (x, y) = point;
                    break;
                default:
                    return Invalid("The launch argument is not supported.", arguments[index]);
            }
        }

        if (selection.Count == 0)
        {
            return Invalid("The launch target path is required.");
        }

        return OperationResult<ChangeIconRequest>.Success(FromSelection(selection) with
        {
            PointerX = x,
            PointerY = y
        });
    }

    /// <summary>Keeps every supported target and reports the rest, so one bad item does not block the others.</summary>
    public static ChangeIconRequest FromSelection(IEnumerable<ShellSelectionItem> selection)
    {
        var service = new ShellSelectionService();
        var targets = new List<TargetItem>();
        var rejected = new List<IconReplacerError>();
        foreach (var item in selection)
        {
            var evaluation = service.Evaluate([item]);
            if (evaluation.Value?.Target is { } target)
            {
                if (!targets.Any(known => string.Equals(
                        known.FullPath, target.FullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    targets.Add(target);
                }
            }
            else
            {
                rejected.Add(evaluation.Value?.Error ?? evaluation.Error);
            }
        }

        return new ChangeIconRequest(targets, rejected, null, null);
    }

    private static bool TryParsePoint(string value, out (int X, int Y) point)
    {
        point = default;
        var parts = value.Split(',');
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var x) ||
            !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var y))
        {
            return false;
        }

        point = (x, y);
        return true;
    }

    private static OperationResult<ChangeIconRequest> Invalid(string message, string? detail = null) =>
        OperationResult<ChangeIconRequest>.Failure(
            new IconReplacerError(ErrorCode.InvalidArgument, message, detail));
}
