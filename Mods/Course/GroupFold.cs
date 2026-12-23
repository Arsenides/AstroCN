using System.Collections.Generic;

namespace Astrolabe.Course;

/// <summary>
/// Which step groups are open. Groups start folded; a click on the heading folds or opens one. The group holding the
/// running step opens when the queue reaches it, once, so it can be folded again by hand.
/// </summary>
sealed class GroupFold
{
    readonly HashSet<string> _open = new();
    string _running = "";

    /// <summary>Groups start folded; a group is folded until opened.</summary>
    public bool IsFolded(string group) => group.Length > 0 && !_open.Contains(group);

    /// <summary>Whether the group's steps are currently shown.</summary>
    public bool IsOpen(string group) => group.Length > 0 && _open.Contains(group);

    public void Open(string group) { if (group.Length > 0) _open.Add(group); }

    public void Fold(string group) => _open.Remove(group);

    public void Clear() { _open.Clear(); _running = ""; }

    /// <summary>Switches a group between folded and open; returns true when it is now open.</summary>
    public bool Toggle(string group)
    {
        if (group.Length == 0) return false;
        if (!_open.Remove(group)) { _open.Add(group); return true; }
        return false;
    }

    /// <summary>
    /// Opens the running step's group when the queue moves into it ("" when nothing runs or the step has no group).
    /// Only the move opens it: folding it by hand afterwards sticks until the queue leaves the group and comes back.
    /// </summary>
    public void FollowRunning(string group)
    {
        if (group == _running) return;
        _running = group;
        Open(group);
    }

    /// <summary>Drops ids that are no longer in the queue so reloading a saved queue starts folded again.</summary>
    public void Prune(IEnumerable<Step> steps)
    {
        if (_open.Count == 0) return;
        var live = new HashSet<string>();
        foreach (Step s in steps)
            if (s.Group.Length > 0) live.Add(s.Group);
        _open.IntersectWith(live);
    }
}
