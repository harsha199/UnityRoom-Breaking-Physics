namespace RageRoom
{
    /// <summary>Every build sent to a phone as a release gets its own number, so they can be told apart.</summary>
    public static class ReleaseVersion
    {
        /// <summary>"0.1.0" gives "0.1.1".</summary>
        public static string Next(string version)
        {
            int dot = version.LastIndexOf('.') + 1;
            return version.Substring(0, dot) + (int.Parse(version.Substring(dot)) + 1);
        }

        public static string NextBuild(string number) => ((int.TryParse(number, out int n) ? n : 0) + 1).ToString();
    }
}
