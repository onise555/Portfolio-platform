using Folio.Domain.Common;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class ProvenanceFacetTests
{
    public static void Run()
    {
        Check.Section("Facets / provenance");
        ProvenanceFacetRules();

        Check.Section("Facets / generation steps");
        GenerationStepRules();
    }

    private static void ProvenanceFacetRules()
    {
        var one = new[] { Step(0) };

        // A facet that records nothing is not a record. Leaving the facet off says the same thing
        // honestly, so an empty one is refused rather than stored.
        Check.Fails(ProvenanceFacet.Create(Array.Empty<GenerationStep>()),
            "facet.steps", "a provenance facet with no steps rejected");
        Check.Fails(ProvenanceFacet.Create(Enumerable.Range(0, 81).Select(i => Step(i)).ToList()),
            "facet.steps", "more than eighty steps rejected");
        Check.Ok(ProvenanceFacet.Create(Enumerable.Range(0, 80).Select(i => Step(i)).ToList()),
            "exactly eighty steps accepted");

        Check.Fails(ProvenanceFacet.Create(new[] { Step(0), Step(2) }),
            "facet.steps_order", "a gap in step order rejected");
        Check.Fails(ProvenanceFacet.Create(new[] { Step(1) }),
            "facet.steps_order", "a pipeline that does not start at zero rejected");
        Check.Fails(ProvenanceFacet.Create(new[] { Step(0), Step(0) }),
            "facet.steps_order", "two steps claiming the same position rejected");

        Check.Fails(ProvenanceFacet.Create(one, summary: new string('s', 401)),
            "facet.summary", "an over-long summary rejected");
        Check.Ok(ProvenanceFacet.Create(one, summary: new string('s', 400)),
            "a summary at the limit accepted");
        Check.True(ProvenanceFacet.Create(one, summary: "   ").Value.Summary is null,
            "a blank summary is stored as null, not as whitespace");

        var reordered = ProvenanceFacet.Create(new[]
        {
            Step(1, StepKind.Clip),
            Step(0, StepKind.Script)
        }).Value;
        Check.True(reordered.Steps[0].Kind == StepKind.Script,
            "steps are stored in pipeline order, not in the order they were passed");

        var sheet = MediaId.New();
        var still = MediaId.New();
        var clip = MediaId.New();

        var written = GenerationStep.Create(0, StepKind.Script, "Claude", "opus-4.6",
            prompt: "A two-minute short about a lighthouse keeper who stops keeping it.",
            iterations: 2, notes: "Third draft kept.").Value;

        var framed = GenerationStep.Create(1, StepKind.Still, "Midjourney", modelVersion: "v7",
            prompt: "Lighthouse at dusk, 35mm, hard side light.",
            negativePrompt: "text, watermark, extra fingers",
            seed: 8842119L, references: new[] { sheet }, output: still,
            iterations: 14, isPublic: false, notes: "Prompt held back for now.").Value;

        var animated = GenerationStep.Create(2, StepKind.Clip, "Kling 2.1",
            references: new[] { still, sheet }, output: clip, iterations: 3).Value;

        const string summary = "Written, framed as stills, then animated a shot at a time.";
        var facet = ProvenanceFacet.Create(new[] { animated, written, framed }, summary);

        Check.Ok(facet, "a fully described provenance facet accepted");
        Check.True(facet.Value.Kind == FacetKind.Provenance, "a provenance facet reports its kind");
        Check.True(facet.Value.Steps.Count == 3, "every step survives Create");
        Check.True(facet.Value.Steps[0].Model == "Claude"
                && facet.Value.Steps[0].ModelVersion == "opus-4.6",
            "a step keeps the model and version it was given");
        Check.True(facet.Value.Steps[1].Seed == 8842119L
                && facet.Value.Steps[1].NegativePrompt == "text, watermark, extra fingers",
            "a step keeps its seed and its negative prompt");
        Check.True(facet.Value.Steps[2].References.Count == 2
                && facet.Value.Steps[2].Output == clip,
            "a step keeps its references and its output");
        Check.True(facet.Value.Summary == summary, "the summary survives Create");

        // Withholding is stored, not applied. The prompt and the seed are still here because
        // hiding them is the projection's job, and the iteration count is readable either way,
        // which is what lets a reader see "14 iterations, prompt withheld" instead of a blank.
        Check.True(!facet.Value.Steps[1].IsPublic
                && facet.Value.Steps[1].Prompt is not null
                && facet.Value.Steps[1].Seed is not null,
            "a withheld step still stores its prompt and seed rather than dropping them");
        Check.True(!facet.Value.Steps[1].IsPublic && facet.Value.Steps[1].Iterations == 14,
            "a withheld step still reports how many attempts it took");
    }

    private static void GenerationStepRules()
    {
        Check.Fails(GenerationStep.Create(-1, StepKind.Still, "Kling 2.1"),
            "step.order", "a negative step order rejected");

        Check.Fails(GenerationStep.Create(0, StepKind.Still, " "),
            "step.model", "a step that does not name its model rejected");
        Check.Fails(GenerationStep.Create(0, StepKind.Still, new string('m', 81)),
            "step.model", "an over-long model name rejected");
        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                modelVersion: new string('v', 41)),
            "step.model_version", "an over-long model version rejected");

        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                prompt: new string('p', 4001)),
            "step.prompt", "an over-long prompt rejected");
        Check.Ok(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                prompt: new string('p', 4000)),
            "a prompt at the limit accepted");
        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                negativePrompt: new string('n', 1001)),
            "step.negative_prompt", "an over-long negative prompt rejected");

        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                references: Enumerable.Range(0, 11).Select(_ => MediaId.New()).ToList()),
            "step.references", "more than ten references rejected");

        var twice = MediaId.New();
        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                references: new[] { twice, twice }),
            "step.references_duplicate", "the same reference fed in twice rejected");
        Check.Ok(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                references: new[] { twice, MediaId.New() }),
            "two different references accepted");

        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1", iterations: 0),
            "step.iterations", "a step that ran zero times rejected");
        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1", iterations: 1000),
            "step.iterations", "an implausible iteration count rejected");
        Check.Ok(GenerationStep.Create(0, StepKind.Still, "Kling 2.1", iterations: 999),
            "an iteration count at the limit accepted");

        Check.Fails(GenerationStep.Create(0, StepKind.Still, "Kling 2.1",
                notes: new string('n', 601)),
            "step.notes", "over-long notes rejected");

        Check.Ok(GenerationStep.Create(0, StepKind.Sound, "ElevenLabs"),
            "a step naming only its position, kind and model accepted");
        // A seed is whatever the tool handed back, so it carries no range of its own.
        Check.Ok(GenerationStep.Create(0, StepKind.Still, "Kling 2.1", seed: -1L),
            "a negative seed accepted");

        var padded = GenerationStep.Create(0, StepKind.Still, "  Kling 2.1  ", prompt: "   ").Value;
        Check.True(padded.Model == "Kling 2.1", "a model name is stored trimmed");
        Check.True(padded.Prompt is null,
            "a blank prompt is stored as null, not as whitespace");
        Check.True(padded.References.Count == 0,
            "a step with no references stores an empty list rather than null");

        // Transparency is the default. Opting out is a deliberate act, not an omission.
        Check.True(GenerationStep.Create(0, StepKind.Still, "Kling 2.1").Value.IsPublic,
            "a step is public unless it says otherwise");
        Check.True(!GenerationStep.Create(0, StepKind.Still, "Kling 2.1", isPublic: false)
                .Value.IsPublic,
            "a step that opts out is stored as withheld");
    }

    private static GenerationStep Step(int order, StepKind kind = StepKind.Still) =>
        GenerationStep.Create(order, kind, "Kling 2.1").Value;
}
