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
            .WithRequestSizeLimit(RequestLimits.FourImagesBytes)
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

        // Re-encoding also strips anything hidden in the file's metadata before the model sees it.
        var images = new List<byte[]>();

        foreach (IFormFile file in files)
        {
            var (jpeg, error) = await ImageProcessor.ReadAsync(file, ImageProcessor.AiPhotoSide, ct);

            if (jpeg is null)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["files"] = [$"{file.FileName}: {error}"] });
            }

            images.Add(jpeg);
        }

        var generator = services.GetRequiredService<ListingDraftGenerator>();
        DraftOutcome outcome = await generator.GenerateAsync(images, ct);

        return outcome.Failure switch
        {
            DraftFailure.None => TypedResults.Ok(outcome.Draft),
            DraftFailure.Busy => Problem(503, "ai_busy", "Many people are using AI suggestions right now. Please try again in a minute."),
            DraftFailure.ModelUnavailable => Problem(503, "ai_unavailable", "AI suggestions are not available right now. Please fill in the details yourself."),
            DraftFailure.NoItem => Problem(422, "ai_no_item", "We could not see an item for sale in this photo. Try a photo of the item itself."),
            _ => Problem(422, "ai_no_result", "We could not describe this photo. Try a clearer picture or fill in the details yourself."),
        };
    }

    private static IResult Problem(int status, string code, string detail) =>
        TypedResults.Problem(statusCode: status, detail: detail, extensions: new Dictionary<string, object?> { ["code"] = code });
}
