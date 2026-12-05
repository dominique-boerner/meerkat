using System.Runtime.CompilerServices;

// What only the shell of Meerkat sets up stays out of what plugins are built against.
[assembly: InternalsVisibleTo("Meerkat")]
[assembly: InternalsVisibleTo("Meerkat.Tests")]
