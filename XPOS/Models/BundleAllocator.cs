namespace Xpos.UI.Models;

// Capacity flow, rather than greedy product picking: alternatives can overlap without starving a required group.
internal static class BundleAllocator
{
    internal record Demand(Guid[] Products, decimal Quantity, bool Reward);
    internal record Result(Dictionary<int, decimal> Reserved, Dictionary<int, decimal> Weights);
    private sealed class Edge(int to, int reverse, decimal capacity, decimal cost)
    {
        internal int To = to, Reverse = reverse;
        internal decimal Capacity = capacity, Cost = cost, Initial = capacity;
    }
    internal static Result? Allocate(PricedLine[] source, Demand[] demands, bool cheapestReward)
    {
        var lines = source.Where(l => !l.ManualOverride && l.ProductId.HasValue).ToArray();
        int start = 0, groupStart = lines.Length + 1, sink = groupStart + demands.Length;
        var graph = Enumerable.Range(0, sink + 1).Select(_ => new List<Edge>()).ToArray();
        void Add(int from, int to, decimal cap, decimal cost)
        {
            var edge = new Edge(to, graph[to].Count, cap, cost); var reverse = new Edge(from, graph[from].Count, 0, -cost);
            graph[from].Add(edge); graph[to].Add(reverse);
        }
        for (int i = 0; i < lines.Length; i++)
        {
            Add(start, i + 1, lines[i].Quantity, 0);
            for (int g = 0; g < demands.Length; g++) if (demands[g].Products.Contains(lines[i].ProductId!.Value))
                Add(i + 1, groupStart + g, lines[i].Quantity, demands[g].Reward ? lines[i].FinalLineTotal / lines[i].Quantity * (cheapestReward ? 1 : -1) : 0);
        }
        for (int g = 0; g < demands.Length; g++) Add(groupStart + g, sink, demands[g].Quantity, 0);
        decimal needed = demands.Sum(d => d.Quantity), flow = 0;
        while (flow < needed)
        {
            var distance = Enumerable.Repeat(decimal.MaxValue, graph.Length).ToArray(); var previous = new (int Node, int Edge)[graph.Length];
            distance[start] = 0;
            for (int pass = 0; pass < graph.Length - 1; pass++)
            {
                bool changed = false;
                for (int node = 0; node < graph.Length; node++) if (distance[node] != decimal.MaxValue)
                    for (int e = 0; e < graph[node].Count; e++)
                    {
                        var edge = graph[node][e]; if (edge.Capacity <= 0 || distance[node] + edge.Cost >= distance[edge.To]) continue;
                        distance[edge.To] = distance[node] + edge.Cost; previous[edge.To] = (node, e); changed = true;
                    }
                if (!changed) break;
            }
            if (distance[sink] == decimal.MaxValue) return null;
            var amount = needed - flow;
            for (int node = sink; node != start; node = previous[node].Node) amount = Math.Min(amount, graph[previous[node].Node][previous[node].Edge].Capacity);
            for (int node = sink; node != start; node = previous[node].Node)
            {
                var (from, e) = previous[node]; var edge = graph[from][e]; edge.Capacity -= amount; graph[node][edge.Reverse].Capacity += amount;
            }
            flow += amount;
        }
        var reserved = new Dictionary<int, decimal>(); var weights = new Dictionary<int, decimal>();
        for (int i = 0; i < lines.Length; i++) foreach (var edge in graph[i + 1].Where(e => e.To >= groupStart && e.To < sink && e.Initial > 0))
        {
            var used = edge.Initial - edge.Capacity; if (used <= 0) continue;
            reserved[lines[i].Key] = reserved.GetValueOrDefault(lines[i].Key) + used;
            if (demands[edge.To - groupStart].Reward) weights[lines[i].Key] = weights.GetValueOrDefault(lines[i].Key) + used * lines[i].FinalLineTotal / lines[i].Quantity;
        }
        return new(reserved, weights.ToDictionary(p => p.Key, p => PricingEngine.Money(p.Value)));
    }
}
