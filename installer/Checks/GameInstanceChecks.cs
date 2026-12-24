using MCoop;
using static MCoop.GameInstance;

internal static class GameInstanceChecks
{
    public static void Run(Action<bool,string> check)
    {
        var game = new Candidate(14, 101, "javaw", 3, true);
        var other = new Candidate(15, 102, "java", 3, true);
        check(Match([game], 100, 3, false) == game, "game window missed");
        check(Match([game with { GameWindow = false }], 100, 3, true)?.Id == 14, "menu proof missed");
        check(Match([game with { GameWindow = false }], 100, 3, false) == null, "unidentified Java window accepted");
        check(Match([game], 102, 3, true) == null, "pre-existing game accepted");
        check(Match([game], 100, 1, true) == null, "other desktop session accepted");
        check(Match([game,other], 100, 3, true) == null, "ambiguous log ownership");
        check(Match([game with { Image = "prismlauncher" }], 100, 3, true) == null, "launcher mistaken for game");
        check(Match([], 100, 3, true) == null, "no game identified");
    }
}
