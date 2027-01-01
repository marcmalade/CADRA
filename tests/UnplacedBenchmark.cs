using System.Collections.Immutable;
using System.Diagnostics;
using Cadra.Core;

internal static partial class Program
{
    private static int UnplacedBenchmark()
    {
        const int copies = 7;
        var source = Project.New();
        var photos = Enumerable.Range(0, 3000).Select(i => new Photo(Guid.NewGuid(), $"Fixture {i}", $"fixture-{i}.png", 640, 480, 96, 96)).ToArray();
        var sample = source with
        {
            Photos = [.. photos],
            Pages = [.. Enumerable.Range(0, 100).Select(page => source.Pages[0] with
            {
                Id = Guid.NewGuid(),
                Placements = photos.Skip(page * 20).Take(20).ToImmutableDictionary(_ => Guid.NewGuid(), p => new Placement(p.Id))
            })]
        };
        Guid[] Previous() => sample.Photos.Where(p => !sample.Pages.Any(pg => pg.Placements.Values.Any(pl => pl.PhotoId == p.Id)))
            .Select(p => p.Id).ToArray();
        Guid[] Current() => Pagination.Unplaced(sample, sample.Photos).Select(p => p.Id).ToArray();
        var expected = Previous();
        if (expected.Length != 1000 || !Current().SequenceEqual(expected)) throw new InvalidOperationException("Filtered selections differ.");
        var previous = new double[copies];
        var current = new double[copies];
        void Measure(Func<Guid[]> code, double[] times, int index)
        {
            var timer = Stopwatch.StartNew();
            var items = code();
            timer.Stop();
            if (!items.SequenceEqual(expected)) throw new InvalidOperationException("Filtered selections differ.");
            times[index] = timer.Elapsed.TotalMilliseconds;
        }
        for (var i = 0; i < copies; i++)
        {
            if (i % 2 == 0) { Measure(Previous, previous, i); Measure(Current, current, i); }
            else { Measure(Current, current, i); Measure(Previous, previous, i); }
        }
        Array.Sort(previous); Array.Sort(current);
        Console.WriteLine(FormattableString.Invariant($"CADRA unplaced 3000 photos / 2000 placements; {copies} runs; median previous={previous[copies / 2]:F3} ms; current={current[copies / 2]:F3} ms; identical order and output"));
        return 0;
    }
}
