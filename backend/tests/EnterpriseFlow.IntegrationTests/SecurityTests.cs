using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EnterpriseFlow.IntegrationTests;

// Day 13 part 4: tests written like an attacker. Each one tries something that must be REFUSED.
[Collection("api")]
public class SecurityTests(ApiFixture fixture)
{
    // =====================================================================
    // 1. File uploads
    // =====================================================================

    [Fact]
    public async Task An_exe_renamed_to_pdf_is_rejected_because_its_first_bytes_are_not_a_pdf()
    {
        var taskId = await CreateTaskAsync(fixture.Acme);
        // "MZ" = the first two bytes of every Windows program (.exe).
        var exe = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00 };

        var response = await UploadAsync(fixture.Acme, taskId, exe, "report.pdf", "application/pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_file_over_10_MB_is_rejected()
    {
        var taskId = await CreateTaskAsync(fixture.Acme);
        var big = new byte[10 * 1024 * 1024 + 1];   // 1 byte over the limit
        "%PDF-1.4\n"u8.CopyTo(big);                  // a real PDF start: only the SIZE is wrong

        var response = await UploadAsync(fixture.Acme, taskId, big, "big.pdf", "application/pdf");

        // 413 when the request-size limit stops it, 400 when our own counting does: both are refusals.
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
    }

    [Fact]
    public async Task A_dangerous_file_name_is_cleaned_before_it_is_stored_or_sent_back()
    {
        var taskId = await CreateTaskAsync(fixture.Acme);

        var upload = await UploadAsync(fixture.Acme, taskId, Pdf, "../../evil.pdf", "application/pdf");
        var id = (await upload.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

        var download = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{id}/download", fixture.Acme.Token, fixture.Acme.OrganizationId);
        download.EnsureSuccessStatusCode();
        var disposition = download.Content.Headers.ContentDisposition!;
        var name = disposition.FileNameStar ?? disposition.FileName ?? "";

        Assert.Equal("attachment", disposition.DispositionType); // always a download, never shown as a page
        Assert.DoesNotContain("/", name);
        Assert.DoesNotContain("\\", name);
    }

    [Fact]
    public async Task Another_company_cannot_download_a_file_even_with_its_exact_id()
    {
        var taskId = await CreateTaskAsync(fixture.Acme);
        var upload = await UploadAsync(fixture.Acme, taskId, Pdf, "acme-secret.pdf", "application/pdf");
        var id = (await upload.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;
        var ali = fixture.Beta.Token;

        // Ali in his own company: the query filter hides Acme's row.
        var withOwnCompany = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{id}/download", ali, fixture.Beta.OrganizationId);
        // Ali pretending to be in Acme: the middleware refuses (he is not a member).
        var withAcmeHeader = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{id}/download", ali, fixture.Acme.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, withOwnCompany.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, withAcmeHeader.StatusCode); // never confirm that it exists
    }

    // =====================================================================
    // 2. Tokens
    // =====================================================================

    [Fact]
    public async Task Control_a_token_we_build_with_the_real_key_is_accepted()
    {
        // Proves our token builder is correct, so the 401s below really mean "refused", not "badly built".
        var danaId = await GetUserIdAsync(fixture.Acme.Token);
        var token = CreateToken(danaId, RealSigningKey, expires: DateTime.UtcNow.AddMinutes(10));

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_token_whose_payload_was_changed_is_refused()
    {
        var danaId = await GetUserIdAsync(fixture.Acme.Token);
        var aliId = await GetUserIdAsync(fixture.Beta.Token);

        // The attacker keeps Dana's signature but swaps the user id inside to Ali's.
        var parts = fixture.Acme.Token.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]));
        var changed = payload.Replace(danaId.ToString(), aliId.ToString());
        Assert.NotEqual(payload, changed); // make sure we really changed something
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(changed))}.{parts[2]}";

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/me", tampered, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        var danaId = await GetUserIdAsync(fixture.Acme.Token);
        var token = CreateToken(danaId, RealSigningKey, expires: DateTime.UtcNow.AddMinutes(-5)); // beyond the 30 s clock skew

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_refused()
    {
        var danaId = await GetUserIdAsync(fixture.Acme.Token);
        var token = CreateToken(danaId, "an-attacker-made-up-this-key-it-is-long-enough-0123456789",
            expires: DateTime.UtcNow.AddMinutes(10));

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unsigned_token_with_alg_none_is_refused()
    {
        // A classic attack: say "no signature needed" in the header and send no signature.
        var danaId = await GetUserIdAsync(fixture.Acme.Token);
        var config = fixture.Services.GetRequiredService<IConfiguration>();
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64UrlEncoder.Encode(
            $$"""{"sub":"{{danaId}}","iss":"{{config["Jwt:Issuer"]}}","aud":"{{config["Jwt:Audience"]}}","exp":{{exp}}}""");

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/me", $"{header}.{payload}.", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task No_token_at_all_is_refused()
    {
        await fixture.EnsureInitializedAsync();

        var response = await fixture.SendAsync(HttpMethod.Get, "/api/projects", null, fixture.Acme.OrganizationId);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // =====================================================================
    // 3. Security headers
    // =====================================================================

    [Fact]
    public async Task Security_headers_are_on_success_AND_on_error_answers()
    {
        await fixture.EnsureInitializedAsync();

        var ok = await fixture.SendAsync(HttpMethod.Get, "/api/me", fixture.Acme.Token, null);
        var unauthorized = await fixture.SendAsync(HttpMethod.Get, "/api/me", null, null);
        var notFound = await fixture.SendAsync(HttpMethod.Get, "/api/projects", fixture.Acme.Token, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);

        foreach (var response in new[] { ok, unauthorized, notFound })
        {
            Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
            Assert.Equal("DENY", Header(response, "X-Frame-Options"));
            Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
            Assert.Contains("default-src 'none'", Header(response, "Content-Security-Policy"));
        }
    }

    [Fact]
    public async Task The_download_keeps_its_own_sandbox_policy()
    {
        var taskId = await CreateTaskAsync(fixture.Acme);
        var upload = await UploadAsync(fixture.Acme, taskId, Pdf, "plan.pdf", "application/pdf");
        var id = (await upload.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

        var download = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{id}/download", fixture.Acme.Token, fixture.Acme.OrganizationId);

        download.EnsureSuccessStatusCode();
        Assert.Contains("sandbox", Header(download, "Content-Security-Policy")); // the middleware did not overwrite it
        Assert.Equal("nosniff", Header(download, "X-Content-Type-Options"));
    }

    // =====================================================================
    // helpers
    // =====================================================================

    private static readonly byte[] Pdf = "%PDF-1.4\n%%EOF\n"u8.ToArray();

    private string RealSigningKey =>
        fixture.Services.GetRequiredService<IConfiguration>()["Jwt:SigningKey"]!;

    private string CreateToken(Guid userId, string signingKey, DateTime expires)
    {
        var config = fixture.Services.GetRequiredService<IConfiguration>();
        var issuedAt = expires.AddMinutes(-15);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256)
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static string Header(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values)) return string.Join(",", values);
        if (response.Content.Headers.TryGetValues(name, out values)) return string.Join(",", values);
        return "";
    }

    private async Task<Guid> CreateTaskAsync(TestCompany company)
    {
        await fixture.EnsureInitializedAsync();
        var project = (await (await fixture.SendAsync(HttpMethod.Post, "/api/projects", company.Token, company.OrganizationId,
            new { name = $"Security {Guid.NewGuid():N}" })).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!;
        var task = (await (await fixture.SendAsync(HttpMethod.Post, "/api/tasks", company.Token, company.OrganizationId,
            new { projectId = project.Id, title = "Security test" })).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!;
        return task.Id;
    }

    private async Task<HttpResponseMessage> UploadAsync(TestCompany company, Guid taskId, byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var form = new MultipartFormDataContent { { file, "file", fileName } };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tasks/{taskId}/attachments") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", company.Token);
        request.Headers.Add("X-Organization-Id", company.OrganizationId.ToString());
        return await fixture.Client.SendAsync(request);
    }

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private sealed record IdRow(Guid Id);
}