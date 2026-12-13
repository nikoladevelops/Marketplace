using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Storage;
using Marketplace.Api.Domain;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Ai;

public static class AiEndpoints
{
    public static void MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/listing-draft", GenerateAsync).WithName("GenerateListingDraft").Produces<ListingDraftResponse>().ProducesValidationProblem().ProducesProblem(422).ProducesProblem(503)
            .WithTags("AI")
            .RequireAuthorization()
            .RequireRateLimiting(RateLimits.Ai)
            .DisableAntiforgery();
    }

    private static async Task<IResult> GenerateAsync(
        IFormFileCollection files, IOptions<AiOptions> options, IServiceProvider services, CancellationToken ct)
    {
        if (!options.Value.IsConfigured)
        {
            return TypedResults.Problem(statusCode: 503, title: "Service Unavailable", detail: "AI suggestions are not configured on this server.",
                extensions: new Dictionary<string, object?> { ["code"] = "ai_not_configured" });
        }

        if (files.Count is 0 or > Ad.MaxImages)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["files"] = [$"Send 1 to {Ad.MaxImages} images."] });
        }

        var images = new List<ImageValidator.ValidatedImage>();

        foreach (IFormFile file in files)
        {
            var (image, error) = await ImageValidator.ReadAsync(file, ct);

            if (image is null)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["files"] = [$"{file.FileName}: {error}"] });
            }

            images.Add(image);
        }

        var generator = services.GetRequiredService<ListingDraftGenerator>();
        ListingDraftResponse? draft = await generator.GenerateAsync(images, ct);

        return draft is null
            ? TypedResults.Problem(statusCode: 422, title: "Unprocessable Content",
                detail: "We could not describe this photo. Try a clearer picture or fill in the details yourself.",
                extensions: new Dictionary<string, object?> { ["code"] = "ai_no_result" })
            : TypedResults.Ok(draft);
    }
}
