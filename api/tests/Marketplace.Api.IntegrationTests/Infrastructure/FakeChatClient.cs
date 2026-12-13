using Microsoft.Extensions.AI;

namespace Marketplace.Api.IntegrationTests.Infrastructure;

// Stands in for the AI model: returns whatever text the test sets, and records what was sent.
public sealed class FakeChatClient : IChatClient
{
    public string NextResponse { get; set; } = """{"title":"Red bicycle","description":"A red city bicycle in good condition with a basket.","category":"Sports & Outdoors"}""";
    public List<ChatMessage> LastMessages { get; } = [];

    // Answers for the next calls, in order (a Bulgarian draft asks twice: describe, then translate).
    // When empty, every call gets NextResponse.
    public Queue<string> Responses { get; } = new();

    // The system instructions of every call since the last Reset.
    public List<string> Instructions { get; } = [];
    public ChatOptions? LastOptions { get; private set; }

    // Runs before the answer: lets a test make the model slow, hang or fail.
    // Gets the request's CancellationToken, like a real HTTP call to the model.
    public Func<CancellationToken, Task>? BeforeAnswer { get; set; }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        LastMessages.Clear();
        LastMessages.AddRange(messages);
        LastOptions = options;
        Instructions.Add(LastMessages[0].Text);
        string answer = Responses.Count > 0 ? Responses.Dequeue() : NextResponse;

        if (BeforeAnswer is not null)
        {
            await BeforeAnswer(cancellationToken);
        }

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}
