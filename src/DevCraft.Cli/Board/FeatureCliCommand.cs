using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;

namespace DevCraft.Cli.Board;

/// <summary>
/// <c>devcraft feature list</c> prints the open board cards from the service; <c>devcraft feature new</c> points to Work
/// Items, where Features are created now (Beta 12 TASK-029). Nothing is read from or written to the legacy feature index.
/// </summary>
public static class FeatureCliCommand
{
    public const string Usage = "Use feature list or feature new.";
    public const string NoCards = "No open features on the board.";

    public static int Run(IReadOnlyList<string> args, IDevCraftApiClient client, TextWriter output, TextWriter error)
    {
        string? verb = args.Count > 0 ? args[0] : null;
        if (string.Equals(verb, "new", StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine(BoardScreen.NewHint);
            return 0;
        }

        if (!string.Equals(verb, "list", StringComparison.OrdinalIgnoreCase))
        {
            error.WriteLine(Usage);
            return 2;
        }

        ApiResult<BoardResponse> board = client.GetBoardAsync().GetAwaiter().GetResult();
        if (!board.IsSuccess || board.Value is null)
        {
            error.WriteLine(board.Message ?? $"The service refused the request ({board.Kind}).");
            return 1;
        }

        List<FeatureCard> cards = board.Value.Columns.SelectMany(c => c.Cards).ToList();
        if (cards.Count == 0)
        {
            output.WriteLine(NoCards);
            return 0;
        }

        foreach (FeatureCard card in cards)
        {
            output.WriteLine(BoardScreen.Label(card));
        }

        return 0;
    }
}
