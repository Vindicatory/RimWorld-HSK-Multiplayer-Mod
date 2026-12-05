using System.Reflection.Emit;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static string? VisualInput(Instruction op)
    {
        if (op.IsCall && op.Symbol is Call c && (c.Name is "get_DrawPos" or "get_CurrentViewRect" or "get_CameraDriver"
            or "ShouldSpawnMotesAt" or "ShouldSpawnMotesAtIntVec" ||
            c.Type is "RimWorld.Selector" or "Verse.Selector" && c.Name is "IsSelected" or "get_SingleSelectedThing" ||
            c.Type.EndsWith("Settings") && c.Name is "get_ShowCasings" or "get_DrawShadows"))
            return c.ToString();
        return op.Code == OpCodes.Ldfld && op.Symbol is FieldUse { Name: "drawPos" } f ? f.FullName : null;
    }

    private static bool SharedMutation(Call c) =>
        c.Type == "RimWorld.FilthMaker" && c.Name == "TryMakeFilth" ||
        c.Type == "Verse.GenSpawn" && c.Name == "Spawn" ||
        c.Type == "Verse.ThingMaker" && c.Name == "MakeThing" ||
        c.Type == "RimWorld.UniqueIDsManager" && c.Name.StartsWith("GetNext") ||
        c.Type == "Verse.AI.Pawn_JobTracker" && c.Name is "StartJob" or "TryTakeOrderedJob" or "EndCurrentJob";

    private static void FindVisualMutations(Method[] roots, List<DeterminismFinding> findings)
    {
        const int depth = 4;
        var byKey = roots.ToLookup(m => m.Key);
        var reachable = roots.Where(m => m.Calls.Any(SharedMutation)).ToHashSet();
        for (int n = 0; n < depth; n++)
        {
            var more = roots.Where(m => !reachable.Contains(m) && m.Calls.Any(c =>
                ResolveTarget(byKey, m, c) is { } next && reachable.Contains(next))).ToArray();
            reachable.UnionWith(more);
        }
        foreach (var root in reachable)
        {
            var ops = root.Details!.Instructions;
            foreach (var source in ops.Where(op => VisualInput(op) != null))
            {
                var reported = new HashSet<string>();
                Walk(root, source.Offset, Array.Empty<bool>(), false, new List<Method> { root }, (sink, path) =>
                {
                    if (!reported.Add(sink.ToString())) return;
                    findings.Add(Finding("Visual simulation input", root, source.Offset,
                        $"{root.FullName} reads {VisualInput(source)} -> " + string.Join(" -> ", path.Skip(1).Select(m => m.FullName).Append(sink.ToString())) +
                        (path.Any(m => HasRandScope(m.Calls)) ? "; path includes Rand.PushState" : "")));
                });
            }
        }

        void Walk(Method method, int source, bool[] args, bool controlled, List<Method> path, Action<Call,List<Method>> report)
        {
            var stack = new List<bool>();
            var locals = new HashSet<int>();
            var joins = new Dictionary<int, bool[]>();
            var ops = method.Details!.Instructions;
            int guardEnd = -1;
            bool Pop()
            {
                if (stack.Count == 0) return false;
                bool v = stack[^1]; stack.RemoveAt(stack.Count - 1); return v;
            }
            for (int i = 0; i < ops.Count; i++)
            {
                var op = ops[i];
                if (joins.Remove(op.Offset, out var incoming))
                    for (int n = 0; n < incoming.Length; n++)
                    {
                        if (n == stack.Count) stack.Add(false);
                        stack[n] |= incoming[n];
                    }
                bool guard = controlled || op.Offset < guardEnd;
                bool input = op.Offset == source;
                int arg = op.Code.Name switch { "ldarg.0" => 0, "ldarg.1" => 1, "ldarg.2" => 2, "ldarg.3" => 3,
                    "ldarg" or "ldarg.s" or "ldarga" or "ldarga.s" => op.Value, _ => -1 };
                if (arg >= 0) { stack.Add(guard || arg < args.Length && args[arg]); continue; }
                if (ReadLocal(op) is int local) { stack.Add(guard || locals.Contains(local)); continue; }
                if (StoreLocal(op) is int dest)
                {
                    if (Pop() || guard) locals.Add(dest); else locals.Remove(dest);
                    continue;
                }
                if (op.Code == OpCodes.Dup) { stack.Add(stack.Count > 0 && stack[^1]); continue; }
                if (op.IsCall && op.Symbol is Call c)
                {
                    string sig = c.Target.Signature;
                    int open = sig.IndexOf('(');
                    int count = 0, nesting = 0;
                    for (int n = open + 1; n < sig.Length - 1; n++)
                    {
                        if (n == open + 1 || sig[n] == ',' && nesting == 0) count++;
                        if (sig[n] == '<') nesting++;
                        if (sig[n] == '>') nesting--;
                    }
                    bool construct = op.Code == OpCodes.Newobj;
                    bool instance = (int.Parse(sig[..sig.IndexOf(':')]) & 32) != 0;
                    var passed = new bool[count + (instance ? 1 : 0)];
                    for (int n = passed.Length - 1; n >= (construct ? 1 : 0); n--) passed[n] = Pop();
                    bool used = guard || passed.Contains(true);
                    if (used && SharedMutation(c)) report(c, path);
                    else if (used && path.Count <= depth && ResolveTarget(byKey, method, c) is { } next &&
                        reachable.Contains(next) && !path.Contains(next))
                    {
                        path.Add(next); Walk(next, -1, passed, guard, path, report); path.RemoveAt(path.Count - 1);
                    }
                    if (construct || !sig[..open].EndsWith(":Void")) stack.Add(input || used);
                    continue;
                }
                var pop = op.Code.StackBehaviourPop;
                int pops = pop == StackBehaviour.Pop0 || pop == StackBehaviour.Varpop ? 0 : pop.ToString().Split('_').Length;
                bool tagged = input;
                for (int n = 0; n < pops; n++) tagged |= Pop();
                if (op.Code.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch)
                {
                    if (op.Code != OpCodes.Switch && op.Value > op.Offset)
                    {
                        var saved = stack.ToArray();
                        if (joins.TryGetValue(op.Value, out var old))
                            for (int n = 0; n < Math.Min(old.Length, saved.Length); n++) saved[n] |= old[n];
                        joins[op.Value] = saved;
                        if (tagged && op.Code.FlowControl == FlowControl.Cond_Branch)
                            guardEnd = i + 1 < ops.Count && ops[i+1].Code == OpCodes.Ret ? int.MaxValue : Math.Max(guardEnd, op.Value);
                    }
                    if (op.Code.FlowControl == FlowControl.Branch) stack.Clear();
                }
                else if (op.Code.FlowControl == FlowControl.Return) stack.Clear();
                else if (op.Code.StackBehaviourPush != StackBehaviour.Push0) stack.Add(tagged || guard);
            }
        }
    }
}
