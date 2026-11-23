using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using UnityEditor;
using UnityEngine;

public class StagePlacementOrderTests
{
    private Dictionary<(int row, int col), HashSet<(int row, int col)>> next;
    private object graph;

    [SetUp]
    public void LoadActualD2ThroughGenerator()
    {
        // The existing generator stays in Assembly-CSharp. Reflection avoids moving
        // unrelated scripts into an asmdef or duplicating CSV parsing/graph merging.
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var csv = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv");
        Assert.That(csv, Is.Not.Null);
        var args = new object[] { csv.text, new List<int[]>(), null, default(Vector2Int) };
        var error = generator.GetMethod("LoadFallback", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, args);
        Assert.That(error, Is.Null, "The production D2 loader and validator must accept the fixture.");
        graph = args[2];
        next = (Dictionary<(int, int), HashSet<(int, int)>>)graph.GetType().GetField("Next").GetValue(graph);
    }

    [Test]
    public void D2Has29CompletePathsAndExpectedCountsForEveryIntermediateNode()
    {
        var order = StagePlacementOrder.GetPlacementOrder(next, out int total);
        Assert.That(total, Is.EqualTo(29));
        Assert.That(next.Count, Is.EqualTo(28));
        Assert.That(next.Values.Sum(exits => exits.Count), Is.EqualTo(35));
        var visits = new Dictionary<(int row, int col), int>();
        int enumerated = 0;
        void Walk((int row, int col) node, List<(int row, int col)> path)
        {
            path.Add(node);
            if (node == (9, 0))
            {
                enumerated++;
                foreach (var step in path)
                    visits[step] = visits.TryGetValue(step, out int count) ? count + 1 : 1;
            }
            else foreach (var target in next[node]) Walk(target, path);
            path.RemoveAt(path.Count - 1);
        }
        foreach (var start in next.Keys.Where(key => key.row == 1)) Walk(start, new List<(int, int)>());
        Assert.That(enumerated, Is.EqualTo(29));
        Assert.That(order.Count, Is.EqualTo(25));
        foreach (var node in order)
            Assert.That(node.paths, Is.EqualTo(visits[(node.row, node.col)]), $"R{node.row} C{node.col}");
        CollectionAssert.AreEqual(new[] { (4, 3, 21), (5, 4, 20), (7, 3, 16) }, order.Take(3));
        CollectionAssert.AreEquivalent(next.Keys.Where(key => key.row >= 2 && key.row <= 8),
            order.Select(node => (node.row, node.col)));
    }

    [Test]
    public void D2OrderUsesDescendingCountsThenAscendingRowAndColumn()
    {
        var order = StagePlacementOrder.GetPlacementOrder(next, out _);
        bool rowTieChecked = false, columnTieChecked = false;
        for (int i = 1; i < order.Count; i++)
        {
            var previous = order[i - 1];
            var current = order[i];
            Assert.That(previous.paths, Is.GreaterThanOrEqualTo(current.paths));
            if (previous.paths != current.paths) continue;
            Assert.That(previous.row, Is.LessThanOrEqualTo(current.row));
            if (previous.row != current.row) rowTieChecked = true;
            else
            {
                columnTieChecked = true;
                Assert.That(previous.col, Is.LessThan(current.col));
            }
        }
        Assert.That(rowTieChecked && columnTieChecked, Is.True, "Exercise both tie breakers.");
    }

    [Test]
    public void GeneratorDelegatesToCoreWithoutMutatingGraph()
    {
        var before = next.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        var expected = StagePlacementOrder.GetPlacementOrder(next, out int total);
        var args = new object[] { 0 };
        var actual = graph.GetType().GetMethod("GetPlacementOrder").Invoke(graph, args);
        CollectionAssert.AreEqual(expected, (System.Collections.IEnumerable)actual);
        Assert.That(args[0], Is.EqualTo(total));
        var reversed = next.Reverse().ToDictionary(pair => pair.Key,
            pair => new HashSet<(int row, int col)>(pair.Value.Reverse()));
        CollectionAssert.AreEqual(expected, StagePlacementOrder.GetPlacementOrder(reversed, out int repeatedTotal));
        Assert.That(repeatedTotal, Is.EqualTo(total));
        CollectionAssert.AreEquivalent(before.Keys, next.Keys);
        foreach (var pair in before) CollectionAssert.AreEquivalent(pair.Value, next[pair.Key]);
    }
}
