using System.Net;
using System.Net.Http.Json;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class DepartmentTests(ApiFixture fixture)
{
    [Fact]
    public async Task Names_are_unique_per_organization_ignoring_case_but_another_company_may_reuse_them()
    {
        await fixture.EnsureInitializedAsync();
        var name = UniqueName("Operations");

        var first = await CreateAsync(fixture.Acme, name, null);
        var sameNameUpperCase = await CreateAsync(fixture.Acme, name.ToUpperInvariant(), null);
        var inBeta = await CreateAsync(fixture.Beta, name, null);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, sameNameUpperCase.StatusCode);
        Assert.Equal(HttpStatusCode.Created, inBeta.StatusCode); // unique per ORGANIZATION, not in the whole system
    }

    [Fact]
    public async Task A_department_cannot_be_its_own_parent_or_be_moved_inside_its_child()
    {
        await fixture.EnsureInitializedAsync();
        var parentName = UniqueName("Engineering");
        var parent = await CreateIdAsync(fixture.Acme, parentName, null);
        var child = await CreateIdAsync(fixture.Acme, UniqueName("Frontend"), parent);

        var ownParent = await UpdateAsync(fixture.Acme, parent, parentName, parent);
        var insideChild = await UpdateAsync(fixture.Acme, parent, parentName, child);

        Assert.Equal(HttpStatusCode.BadRequest, ownParent.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, insideChild.StatusCode);
    }

    [Fact]
    public async Task A_department_with_sub_departments_cannot_be_deleted_until_they_are_gone()
    {
        await fixture.EnsureInitializedAsync();
        var parent = await CreateIdAsync(fixture.Acme, UniqueName("Sales"), null);
        var child = await CreateIdAsync(fixture.Acme, UniqueName("Sales East"), parent);

        var refused = await DeleteAsync(fixture.Acme, parent);
        var childDeleted = await DeleteAsync(fixture.Acme, child);
        var parentDeleted = await DeleteAsync(fixture.Acme, parent);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, childDeleted.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, parentDeleted.StatusCode);
        Assert.DoesNotContain(await ListAsync(fixture.Acme), d => d.Id == parent);
    }

    [Fact]
    public async Task Members_are_assigned_only_within_their_organization_and_Beta_cannot_touch_Acme_departments()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var acmeDepartment = await CreateIdAsync(fixture.Acme, UniqueName("Support"), null);
        var betaDepartment = await CreateIdAsync(fixture.Beta, UniqueName("Beta support"), null);

        // Assigning: inside Acme = OK; a Beta department = refused (the id is client input).
        Assert.Equal(HttpStatusCode.OK, (await AssignAsync(mona, acmeDepartment)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AssignAsync(mona, betaDepartment)).StatusCode);
        Assert.Equal(1, (await ListAsync(fixture.Acme)).Single(d => d.Id == acmeDepartment).MemberCount);

        // Beta cannot see, rename or delete Acme's department.
        Assert.DoesNotContain(await ListAsync(fixture.Beta), d => d.Id == acmeDepartment);
        Assert.Equal(HttpStatusCode.NotFound, (await UpdateAsync(fixture.Beta, acmeDepartment, "Hacked", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(fixture.Beta, acmeDepartment)).StatusCode);

        // A Member (no org.manage) cannot create departments.
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAsync(mona.Company, UniqueName("Mona's team"), null)).StatusCode);
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private Task<HttpResponseMessage> CreateAsync(TestCompany company, string name, Guid? parentDepartmentId) =>
        fixture.SendAsync(HttpMethod.Post, "/api/departments", company.Token, company.OrganizationId, new { name, parentDepartmentId });

    private async Task<Guid> CreateIdAsync(TestCompany company, string name, Guid? parentDepartmentId) =>
        (await (await CreateAsync(company, name, parentDepartmentId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private Task<HttpResponseMessage> UpdateAsync(TestCompany company, Guid id, string name, Guid? parentDepartmentId) =>
        fixture.SendAsync(HttpMethod.Patch, $"/api/departments/{id}", company.Token, company.OrganizationId, new { name, parentDepartmentId });

    private Task<HttpResponseMessage> DeleteAsync(TestCompany company, Guid id) =>
        fixture.SendAsync(HttpMethod.Delete, $"/api/departments/{id}", company.Token, company.OrganizationId);

    private async Task<List<DepartmentRow>> ListAsync(TestCompany company) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/departments", company.Token, company.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<DepartmentRow>>())!;

    private async Task<HttpResponseMessage> AssignAsync(TestMember member, Guid? departmentId)
    {
        var members = await (await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<MemberRow>>();
        var memberId = members!.Single(m => string.Equals(m.Email, member.Email, StringComparison.OrdinalIgnoreCase)).MemberId;
        return await fixture.SendAsync(HttpMethod.Patch, $"/api/members/{memberId}/department",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { departmentId });
    }

    private sealed record IdRow(Guid Id);
    private sealed record MemberRow(Guid MemberId, string Email);
    private sealed record DepartmentRow(Guid Id, string Name, Guid? ParentDepartmentId, int MemberCount);
}