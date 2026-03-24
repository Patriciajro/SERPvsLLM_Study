using App.Core.Contracts;

namespace App.Core.Services;

public sealed class RunScheduler
{
    private static readonly HashSet<string> DisabledSystemIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "meta-ai"
    };

    public IReadOnlyList<RunJob> BuildJobs(ProjectDefinition project)
    {
        var jobs = new List<RunJob>();
        var systems = project.Systems
            .Where(s => s.Enabled)
            .Where(s => !DisabledSystemIds.Contains(s.Id))
            .ToList();

        for (var repetition = 0; repetition < project.Repetitions; repetition++)
        {
            if (string.Equals(project.SchedulingOrder, "query-first", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var query in project.Queries)
                {
                    foreach (var system in systems)
                    {
                        jobs.Add(CreateJob(system, query));
                    }
                }
            }
            else
            {
                foreach (var system in systems)
                {
                    foreach (var query in project.Queries)
                    {
                        jobs.Add(CreateJob(system, query));
                    }
                }
            }
        }

        return jobs;
    }

    private static RunJob CreateJob(StudySystem system, QuerySpec query)
    {
        var steps = new List<JobStep>
        {
            new("Navigate", false, false, 0),
            new("SubmitQuery", false, false, 1),
            new(system.Type == SystemType.Serp ? "CapturePage1" : "CaptureResponse", false, true, 2)
        };

        if (system.Type == SystemType.Serp)
        {
            var pagesToCapture = Math.Max(2, query.SerpPages);
            for (var page = 2; page <= pagesToCapture; page++)
            {
                steps.Add(new JobStep($"CapturePage{page}", false, true, steps.Count));
            }
        }

        return new RunJob
        {
            SystemId = system.Id,
            QueryId = query.Id,
            Lang = query.Lang,
            Steps = steps
        };
    }
}
