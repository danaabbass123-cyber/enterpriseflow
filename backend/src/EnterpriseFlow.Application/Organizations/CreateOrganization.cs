using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Application.Organizations;

public sealed record CreateOrganizationRequest(string Name);

public sealed class CreateOrganizationHandler(
    IOrganizationRepository organizations,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<MyOrganization>> HandleAsync(CreateOrganizationRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 200)
            return Result<MyOrganization>.Failure(new Error(
                "validation_failed", "One or more fields are invalid.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["name"] = ["Organization name is required (max 200 characters)."] }));

        var slug = await GenerateUniqueSlugAsync(name, cancellationToken);
        var organization = Organization.Create(name, slug);
        organizations.Add(organization);

        // The creator becomes the Owner: a membership row with the Owner role.
        organizations.AddMember(OrganizationMember.Create(
            organization.Id, currentUser.UserId, BuiltInRoles.OwnerId, DateTime.UtcNow));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<MyOrganization>.Success(new MyOrganization(organization.Id, organization.Name, organization.Slug, "Owner"));
    }

    private async Task<string> GenerateUniqueSlugAsync(string name, CancellationToken cancellationToken)
    {
        var baseSlug = Slugify(name);
        var slug = baseSlug;
        var suffix = 2;
        while (await organizations.SlugExistsAsync(slug, cancellationToken))
            slug = $"{baseSlug}-{suffix++}";
        return slug;
    }

    private static string Slugify(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = string.Join('-', new string(chars).Split('-', StringSplitOptions.RemoveEmptyEntries));
        if (slug.Length == 0) return "org";
        return slug.Length > 80 ? slug[..80] : slug;
    }
}