// Verification build only (not part of the kit): lets the tests reach the editor tools' internal helpers, such as the
// content tables in DefaultContent and FxContent, without making them public in the kit.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tests")]
