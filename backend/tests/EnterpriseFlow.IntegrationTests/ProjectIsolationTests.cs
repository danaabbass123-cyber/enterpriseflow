using System.Net;
using System.Net.Http.Json;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class ProjectIsolationTests(ApiFixture fixture)
{
    [Fact]
    public async Task Beta_cannot_read_an_Acme_project_even_with_its_id()
    {
        await fixture.EnsureInitializedAsync();
        var project = await CreateProjectAsync(fixture.Acme, UniqueName("Acme secret"));

        var response = await fixture.SendAsync(HttpMethod.Get, $"/api/projects/{project.Id}",
            fixture.Beta.Token, fixture.Beta.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Beta_cannot_update_or_delete_an_Acme_project_and_nothing_changes()
    {
        await fixture.EnsureInitializedAsync();
        var name = UniqueName("Acme roadmap");
        var project = await CreateProjectAsync(fixture.Acme, name);

        var update = await fixture.SendAsync(HttpMethod.Patch, $"/api/projects/{project.Id}",
            fixture.Beta.Token, fixture.Beta.OrganizationId, new { name = "Hacked", status = "Active" });
        var delete = await fixture.SendAsync(HttpMethod.Delete, $"/api/projects/{project.Id}",
            fixture.Beta.Token, fixture.Beta.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);

        var stillThere = await (await fixture.SendAsync(HttpMethod.Get, $"/api/projects/{project.Id}",
                fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProjectRow>();
        Assert.Equal(name, stillThere!.Name);
    }

    [Fact]
    public async Task Project_list_contains_only_the_own_organization()
    {
        await fixture.EnsureInitializedAsync();
        var acmeName = UniqueName("Only Acme");
        var betaName = UniqueName("Only Beta");
        await CreateProjectAsync(fixture.Acme, acmeName);
        await CreateProjectAsync(fixture.Beta, betaName);

        var acmeList = await ListProjectNamesAsync(fixture.Acme);

        Assert.Contains(acmeName, acmeList);
        Assert.DoesNotContain(betaName, acmeList);
    }

    [Fact]
    public async Task OrganizationId_sent_in_the_body_is_ignored()
    {
        await fixture.EnsureInitializedAsync();
        var name = UniqueName("Sneaky");

        // Dana works in Acme but tries to create the project in Beta through the body.
        var response = await fixture.SendAsync(HttpMethod.Post, "/api/projects",
            fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { name, organizationId = fixture.Beta.OrganizationId });
        response.EnsureSuccessStatusCode();

        Assert.Contains(name, await ListProjectNamesAsync(fixture.Acme));
        Assert.DoesNotContain(name, await ListProjectNamesAsync(fixture.Beta));
    }

    [Fact]
    public async Task Due_date_before_start_date_returns_400_with_a_field_error()
    {
        await fixture.EnsureInitializedAsync();

        var response = await fixture.SendAsync(HttpMethod.Post, "/api/projects",
            fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { name = UniqueName("Bad dates"), startDate = "2026-12-20", dueDate = "2026-12-01" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblem>();
        Assert.True(problem!.Errors.ContainsKey("dueDate"));
    }

    [Fact]
    public async Task Deleted_project_is_not_found_and_not_listed()
    {
        await fixture.EnsureInitializedAsync();
        var name = UniqueName("To delete");
        var project = await CreateProjectAsync(fixture.Acme, name);

        (await fixture.SendAsync(HttpMethod.Delete, $"/api/projects/{project.Id}",
            fixture.Acme.Token, fixture.Acme.OrganizationId)).EnsureSuccessStatusCode();

        var get = await fixture.SendAsync(HttpMethod.Get, $"/api/projects/{project.Id}",
            fixture.Acme.Token, fixture.Acme.OrganizationId);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.DoesNotContain(name, await ListProjectNamesAsync(fixture.Acme));
    }

    // ---------- helpers ----------

        private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private async Task<ProjectRow> CreateProjectAsync(TestCompany company, string name)
    {
        var response = await fixture.SendAsync(HttpMethod.Post, "/api/projects",
            company.Token, company.OrganizationId, new { name });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProjectRow>())!;
    }

    private async Task<List<string>> ListProjectNamesAsync(TestCompany company)
    {
        var page = await (await fixture.SendAsync(HttpMethod.Get, "/api/projects?pageSize=100",
                company.Token, company.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ProjectPage>();
        return page!.Items.Select(p => p.Name).ToList();
    }

    private sealed record ProjectRow(Guid Id, string Name, string Status);
    private sealed record ProjectPage(List<ProjectRow> Items, int TotalCount);
    private sealed record ValidationProblem(Dictionary<string, string[]> Errors);
}