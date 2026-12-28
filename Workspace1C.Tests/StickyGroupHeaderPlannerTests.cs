using System.Collections.Generic;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Xunit;

namespace Workspace1C.Tests;

public class StickyGroupHeaderPlannerTests
{
    [Fact]
    public void ResolveChain_ReturnsEmpty_WhenDisabledOrAtTop()
    {
        var root = new GroupNodeViewModel(new Group { Name = "Типовые" });
        var child = new GroupNodeViewModel(new Group { Name = "RUS" }, root);
        var ib = new Infobase { Name = "Бухгалтерия" };
        child.Items.Add(ib);
        root.Items.Add(child);

        var roots = new object[] { root };

        Assert.Empty(StickyGroupHeaderPlanner.ResolveChain(roots, ib, enabled: false, scrollOffset: 50));
        Assert.Empty(StickyGroupHeaderPlanner.ResolveChain(roots, ib, enabled: true, scrollOffset: 0));
        Assert.Empty(StickyGroupHeaderPlanner.ResolveChain(roots, ib, enabled: true, scrollOffset: 2));
    }

    [Fact]
    public void ResolveChain_ReturnsFullAncestorChain_ForNestedInfobase()
    {
        var root = new GroupNodeViewModel(new Group { Name = "Типовые" });
        var sub = new GroupNodeViewModel(new Group { Name = "RUS" }, root);
        var ib = new Infobase { Name = "Бухгалтерия" };
        sub.Items.Add(ib);
        root.Items.Add(sub);

        var chain = StickyGroupHeaderPlanner.ResolveChain(new object[] { root }, ib, enabled: true, scrollOffset: 120);

        Assert.Equal(2, chain.Count);
        Assert.Same(root, chain[0]);
        Assert.Same(sub, chain[1]);
    }

    [Fact]
    public void ResolveChain_ExcludesGroupItself_WhenTopVisibleItemIsGroup()
    {
        var root = new GroupNodeViewModel(new Group { Name = "Типовые" });
        var sub = new GroupNodeViewModel(new Group { Name = "RUS" }, root);
        root.Items.Add(sub);

        var chainForRoot = StickyGroupHeaderPlanner.ResolveChain(new object[] { root }, root, enabled: true, scrollOffset: 40);
        var chainForSub = StickyGroupHeaderPlanner.ResolveChain(new object[] { root }, sub, enabled: true, scrollOffset: 40);

        Assert.Empty(chainForRoot);
        Assert.Single(chainForSub);
        Assert.Same(root, chainForSub[0]);
    }

    [Fact]
    public void AreSameChain_DetectsReferenceEquality()
    {
        var g1 = new GroupNodeViewModel(new Group { Name = "A" });
        var g2 = new GroupNodeViewModel(new Group { Name = "B" });

        Assert.True(StickyGroupHeaderPlanner.AreSameChain(new[] { g1, g2 }, new[] { g1, g2 }));
        Assert.False(StickyGroupHeaderPlanner.AreSameChain(new[] { g1 }, new[] { g1, g2 }));
        Assert.False(StickyGroupHeaderPlanner.AreSameChain(new[] { g1 }, new[] { g2 }));
    }

    [Fact]
    public void CountVisibleRowsBefore_CountsOnlyExpandedRows()
    {
        var g1 = new GroupNodeViewModel(new Group { Name = "G1" }) { IsExpanded = true };
        g1.Items.Add(new Infobase { Name = "B1" });
        g1.Items.Add(new Infobase { Name = "B2" });

        var g2 = new GroupNodeViewModel(new Group { Name = "G2" }) { IsExpanded = false };
        g2.Items.Add(new Infobase { Name = "Hidden1" });
        g2.Items.Add(new Infobase { Name = "Hidden2" });

        var g3 = new GroupNodeViewModel(new Group { Name = "G3" }) { IsExpanded = true };
        var sub = new GroupNodeViewModel(new Group { Name = "Sub" }, g3) { IsExpanded = true };
        g3.Items.Add(sub);

        var roots = new object[] { g1, g2, g3 };
        // G1(0), B1(1), B2(2), G2(3 — collapsed, hidden children skipped), G3(4), Sub(5)
        Assert.Equal(0, StickyGroupHeaderPlanner.CountVisibleRowsBefore(roots, g1));
        Assert.Equal(3, StickyGroupHeaderPlanner.CountVisibleRowsBefore(roots, g2));
        Assert.Equal(4, StickyGroupHeaderPlanner.CountVisibleRowsBefore(roots, g3));
        Assert.Equal(5, StickyGroupHeaderPlanner.CountVisibleRowsBefore(roots, sub));
    }
}
