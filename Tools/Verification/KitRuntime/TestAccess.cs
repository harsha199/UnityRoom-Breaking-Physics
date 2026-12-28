// Verification build only (not part of the kit): lets the tests reach the runtime's internal members, such as
// LevelBudgets.Current's setter, without making them public in the game.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]
