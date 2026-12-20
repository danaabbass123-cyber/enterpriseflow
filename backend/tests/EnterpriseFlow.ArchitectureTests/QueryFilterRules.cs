using System.Text.RegularExpressions;

namespace EnterpriseFlow.ArchitectureTests;

// Rule 1 of the platform lesson, enforced forever: switching off the tenant filter is allowed
// in exactly two classes, each with a written reason. Anywhere else = a failing build.
public class QueryFilterRules
{
        // Every place that crosses the company wall, and WHY. Adding a name here needs a written reason.
    private static readonly string[] AllowedClasses =
    [
        "MembershipReader",     // Day 5: checks "is this user a member?" BEFORE a company is chosen
        "MemberRepository",     // Day 5: FindAnyAsync, accepting an invitation before there is a company context
        "InvitationRepository", // Day 5: GetByTokenHashAsync, the secret token is the proof (looked up by its hash only)
        "PlatformReader"        // Day 13: the platform world (numbers and statuses only)
    ];

    private static readonly Regex Call = new(@"\.IgnoreQueryFilters\s*\(", RegexOptions.Compiled);
    private static readonly Regex ClassDeclaration = new(@"\bclass\s+(\w+)", RegexOptions.Compiled);

    [Fact]
    public void IgnoreQueryFilters_is_used_only_in_the_two_allowed_classes()
    {
        var offenders = new List<string>();
        var allowedUses = 0;

        foreach (var file in SourceFiles())
        {
            var code = File.ReadAllText(file);
            foreach (Match use in Call.Matches(code))
            {
                // Which class is this call inside? The last "class X" written before it.
                var owner = ClassDeclaration.Matches(code[..use.Index]).LastOrDefault()?.Groups[1].Value ?? "(no class)";
                if (AllowedClasses.Contains(owner)) allowedUses++;
                else offenders.Add($"{Path.GetFileName(file)}: class {owner}");
            }
        }

        Assert.True(offenders.Count == 0,
            "IgnoreQueryFilters() switches off tenant isolation. Only allowed in "
            + string.Join(" and ", AllowedClasses) + ". Found in: " + string.Join("; ", offenders));
        Assert.True(allowedUses > 0, "Sanity check: the allowed uses should be found (is the src folder right?).");
    }

    private static IEnumerable<string> SourceFiles()
    {
        // Walk up from the test's bin folder until we find the folder that contains src\EnterpriseFlow.Api.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "EnterpriseFlow.Api")))
            directory = directory.Parent;
        if (directory is null)
            throw new DirectoryNotFoundException("Could not find the src folder.");

        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(directory.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}bin{separator}") && !f.Contains($"{separator}obj{separator}"));
    }
}