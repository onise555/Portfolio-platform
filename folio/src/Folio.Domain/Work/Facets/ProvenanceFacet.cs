using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// The stage of the pipeline a single generation belongs to, in roughly the order the work
/// happens: the writing, the references built from it, the stills, the clips those stills become,
/// and the finishing passes. Naming the stage is what lets a reader tell one model's contribution
/// from another's inside one piece, rather than reading the whole thing as "made by AI".
/// </summary>
public enum StepKind { Script, Reference, Still, Clip, Upscale, Grade, Sound, Cut }

/// <summary>
/// One generation: which model ran, what it was given, what came out, and how many attempts it
/// took to get there.
///
/// <para>Almost everything here is optional because almost everything here is a disclosure. What
/// is required is the position in the pipeline and the name of the model, because a step that
/// cannot say which model produced it is not a record of anything.</para>
///
/// <para>No redaction happens in this type, and none should be added to it. <see cref="IsPublic"/>
/// is a stored flag and nothing more: the step keeps every value it was given, and the projection
/// that builds a public view decides what a particular reader is shown. Filtering here would
/// throw away the owner's own copy of a prompt in order to hide it from a stranger, which is a
/// read concern solved by destroying data.</para>
/// </summary>
public sealed record GenerationStep
{
    public const int MaxModel = 80;
    public const int MaxModelVersion = 40;
    public const int MaxPrompt = 4000;
    public const int MaxNegativePrompt = 1000;
    public const int MaxReferences = 10;
    public const int MaxNotes = 600;

    private GenerationStep(
        int order, StepKind kind, string model, string? modelVersion, string? prompt,
        string? negativePrompt, long? seed, IReadOnlyList<MediaId> references, MediaId? output,
        int? iterations, bool isPublic, string? notes)
    {
        Order = order;
        Kind = kind;
        Model = model;
        ModelVersion = modelVersion;
        Prompt = prompt;
        NegativePrompt = negativePrompt;
        Seed = seed;
        References = references;
        Output = output;
        Iterations = iterations;
        IsPublic = isPublic;
        Notes = notes;
    }

    public int Order { get; }
    public StepKind Kind { get; }
    public string Model { get; }
    public string? ModelVersion { get; }
    public string? Prompt { get; }
    public string? NegativePrompt { get; }
    public long? Seed { get; }
    public IReadOnlyList<MediaId> References { get; }
    public MediaId? Output { get; }
    public int? Iterations { get; }

    // Stored, never applied. Hiding the prompt, the negative prompt and the seed is the read
    // model's job; see the type comment before adding any filtering here.
    public bool IsPublic { get; }

    public string? Notes { get; }

    public static Result<GenerationStep> Create(
        int order,
        StepKind kind,
        string model,
        string? modelVersion = null,
        string? prompt = null,
        string? negativePrompt = null,
        long? seed = null,
        IReadOnlyList<MediaId>? references = null,
        MediaId? output = null,
        int? iterations = null,
        bool isPublic = true,
        string? notes = null)
    {
        if (order < 0)
            return Fail(new Error("step.order", "Step order cannot be negative."));

        if (string.IsNullOrWhiteSpace(model) || model.Trim().Length > MaxModel)
            return Fail(new Error("step.model", $"Model is required (max {MaxModel} chars)."));

        if (modelVersion is not null && modelVersion.Trim().Length > MaxModelVersion)
            return Fail(new Error("step.model_version",
                $"Model version is at most {MaxModelVersion} chars."));

        if (prompt is not null && prompt.Trim().Length > MaxPrompt)
            return Fail(new Error("step.prompt", $"Prompt is at most {MaxPrompt} chars."));

        if (negativePrompt is not null && negativePrompt.Trim().Length > MaxNegativePrompt)
            return Fail(new Error("step.negative_prompt",
                $"Negative prompt is at most {MaxNegativePrompt} chars."));

        var fed = references ?? Array.Empty<MediaId>();
        if (fed.Count > MaxReferences)
            return Fail(new Error("step.references", $"At most {MaxReferences} references."));
        // The same reference listed twice says the model was given it twice, which it was not.
        if (fed.Distinct().Count() != fed.Count)
            return Fail(new Error("step.references_duplicate", "References must be unique."));

        if (iterations is not null and (< 1 or > 999))
            return Fail(new Error("step.iterations", "Iterations must be between 1 and 999."));

        if (notes is not null && notes.Trim().Length > MaxNotes)
            return Fail(new Error("step.notes", $"Notes are at most {MaxNotes} chars."));

        return Result<GenerationStep>.Ok(new GenerationStep(
            order, kind, model.Trim(), Clean(modelVersion), Clean(prompt), Clean(negativePrompt),
            seed, fed.ToList(), output, iterations, isPublic, Clean(notes)));
    }

    private static Result<GenerationStep> Fail(Error error) => Result<GenerationStep>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// How AI-assisted work was actually made: which model ran at which stage, what was fed into it,
/// and how many attempts stand behind the frame on screen.
///
/// <para>This facet is what separates showing AI output from showing AI craft. The model named,
/// the references fed in, the number of attempts: that is the difference between a result and an
/// account of how the result was arrived at. Nobody is required to fill this in, and an item
/// without it is not suspect. A filled one is the evidence.</para>
///
/// <para>Transparency here is optional, not compulsory. A step with
/// <see cref="GenerationStep.IsPublic"/> set to false hides its prompt, its negative prompt and
/// its seed, while <see cref="GenerationStep.Iterations"/> stays visible either way, so a reader
/// still sees "3 iterations, prompt withheld" rather than a blank. That keeps the truth about the
/// process on the page without forcing anyone to give away how they work. Withholding a prompt is
/// a working method, not a confession.</para>
///
/// <para>The hiding itself is not implemented here and must not be. See
/// <see cref="GenerationStep.IsPublic"/>.</para>
/// </summary>
public sealed record ProvenanceFacet : WorkFacet
{
    public const int MaxSteps = 80;
    public const int MaxSummary = 400;

    private ProvenanceFacet(IReadOnlyList<GenerationStep> steps, string? summary)
    {
        Steps = steps;
        Summary = summary;
    }

    public override FacetKind Kind => FacetKind.Provenance;

    public IReadOnlyList<GenerationStep> Steps { get; }
    public string? Summary { get; }

    public static Result<ProvenanceFacet> Create(
        IReadOnlyList<GenerationStep> steps,
        string? summary = null)
    {
        // A provenance facet with no steps claims to record how the work was made while recording
        // nothing. Leaving the facet off says that honestly; an empty one does not.
        if (steps.Count == 0)
            return Fail(new Error("facet.steps", "At least one generation step is required."));
        if (steps.Count > MaxSteps)
            return Fail(new Error("facet.steps", $"At most {MaxSteps} generation steps."));

        // Steps are a pipeline, so they are stored in the order they ran rather than the order
        // they were entered. A gap or a repeat means a step was lost or duplicated on the way in,
        // and a half-recorded pipeline is worse evidence than none at all.
        var pipeline = steps.OrderBy(s => s.Order).ToList();
        for (var i = 0; i < pipeline.Count; i++)
        {
            if (pipeline[i].Order != i)
                return Fail(new Error("facet.steps_order",
                    "Step orders must be contiguous starting at 0."));
        }

        if (summary is not null && summary.Trim().Length > MaxSummary)
            return Fail(new Error("facet.summary", $"Summary is at most {MaxSummary} chars."));

        return Result<ProvenanceFacet>.Ok(new ProvenanceFacet(pipeline, Clean(summary)));
    }

    private static Result<ProvenanceFacet> Fail(Error error) => Result<ProvenanceFacet>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
