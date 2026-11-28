namespace Bryk.Application.Coach;

/// <summary>
/// The language model behind the Coach. One call: a system prompt and a user prompt in, the model's raw
/// text out (expected to be a JSON object; <see cref="CoachProposalParser"/> does the defensive parsing).
/// </summary>
public interface ICoachLlm
{
    /// <summary>The model id actually used (shown on the review as its author).</summary>
    string Model { get; }

    Task<string> CompleteAsync(string systemPrompt, string userPrompt, CancellationToken ct = default);
}

/// <summary>Thrown when the model can't be reached or returns nothing usable. Mapped to 502 by the API.</summary>
public class CoachLlmException(string message, Exception? inner = null) : Exception(message, inner);
