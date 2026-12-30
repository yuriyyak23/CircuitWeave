namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Checks the exact version chain per bank and predecessor before register allocation.</summary>
internal static class TransactionMemoryVersions
{
    internal static Dictionary<string, TransactionBlockOrder> Check(BehavioralFunctionBoundary boundary, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        BehavioralFunctionBody body = boundary.Body;
        if (body?.Blocks is not { Count: >= 2 and <= 64 } || body.BlockArguments is null ||
            boundary.MemoryTargets is not { Count: >= 1 and <= 4 } ||
            boundary.Parameters.Where((p, i) => p.Ordinal != i || !BehavioralScalarTypeRules.IsCanonical(p.Type)).Any())
            throw new InvalidDataException("Invalid transaction boundary or scalar signature.");
        Dictionary<string, int> ordinal = body.Blocks.Select((block, index) => (block.Id, index))
            .ToDictionary(pair => pair.Id, pair => pair.index, StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> predecessors = body.Blocks.ToDictionary(block => block.Id,
            _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            foreach (string next in new[] { block.TrueTarget, block.FalseTarget }.OfType<string>())
                if (!predecessors.TryGetValue(next, out HashSet<string>? incomingBlocks) || !incomingBlocks.Add(block.Id))
                    throw new InvalidDataException("Unknown or repeated transaction successor.");
        HashSet<string> targets = boundary.MemoryTargets.Select(target => target.Id).ToHashSet(StringComparer.Ordinal);
        Dictionary<(string BlockId, string TargetId), BehavioralMemoryBlockVersion> states = boundary.MemoryBlockVersions.ToDictionary(row => (row.BlockId, row.TargetId));
        Dictionary<(string BlockId, string TargetId), BehavioralMemoryPhi> phis = boundary.MemoryPhis.ToDictionary(phi => (phi.BlockId, phi.TargetId));
        ILookup<(string BlockId, string TargetId), BehavioralMemoryOperation> effects = boundary.MemoryOperations.ToLookup(effect => (effect.BlockId, effect.TargetId));
        // The serialized projection preserves the global source order across
        // banks, including both arms of predicated calls. Do not repair a
        // reordered checkpoint by sorting independently for each bank.
        Dictionary<string, int> lastPosition = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (BehavioralMemoryOperation effect in boundary.MemoryOperations)
        {
            token.ThrowIfCancellationRequested();
            if (effect.Order <= lastPosition.GetValueOrDefault(effect.BlockId, -1))
                throw new InvalidDataException("Memory effects differ from the block execution order.");
            lastPosition[effect.BlockId] = effect.Order;
        }
        Dictionary<(string TargetId, int Version), string> identities = boundary.MemoryVersionIdentities.ToDictionary(id => (id.TargetId, id.Version), id => id.SourceVersionId);
        if (targets.Count != boundary.MemoryTargets.Count ||
            states.Count != targets.Count * body.Blocks.Count ||
            states.Keys.Any(key => !targets.Contains(key.TargetId) || !ordinal.ContainsKey(key.BlockId)) ||
            phis.Keys.Any(key => !states.ContainsKey(key)) ||
            effects.Any(group => !states.ContainsKey(group.Key)) ||
            identities.Keys.Any(key => !targets.Contains(key.TargetId) || key.Version < 0) ||
            boundary.MemoryVersionIdentities.Select(row => (row.TargetId, row.SourceVersionId)).Distinct().Count() != identities.Count)
            throw new InvalidDataException("Transaction memory versions must bind exact typed blocks and targets.");


        foreach (BehavioralMemoryRegionTarget target in boundary.MemoryTargets)
        {
            if (string.IsNullOrWhiteSpace(target.Id) ||
                string.IsNullOrWhiteSpace(target.BackingRegionId) ||
                !StringComparer.Ordinal.Equals(target.Id, target.BackingRegionId) ||
                target.ElementCount <= 0 || target.ElementOffset < 0 ||
                target.CurrentVersion < 0)
                throw new InvalidDataException("Transaction memory target lacks one canonical backing region.");
            string Source(int version) => identities.TryGetValue((target.Id, version), out string? identity) &&
                !string.IsNullOrWhiteSpace(identity) ? identity :
                    throw new InvalidDataException("Transaction memory version lacks its source identity.");
            HashSet<int> definitions = new HashSet<int> { target.CurrentVersion };
            if (Source(target.CurrentVersion) != "mem_v0")
                throw new InvalidDataException("Transaction initial memory version disagrees with source SSA.");
            foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            {
                token.ThrowIfCancellationRequested();
                (string, string) key = (block.Id, target.Id);
                BehavioralMemoryBlockVersion state = states[key];
                HashSet<string> pred = predecessors[block.Id];
                Dictionary<string, int> incoming = pred.ToDictionary(id => id, id => states[(id, target.Id)].ExitVersion, StringComparer.Ordinal);
                int current = state.EntryVersion;
                // Match source SSA even for a read-only bank. A backedge carries a
                // version through the header, but plain joins with identical versions
                // inherit it and must not manufacture an extra definition.
                bool loopHeader = pred.Any(id => ordinal[id] >= ordinal[block.Id]);
                bool needPhi = loopHeader || incoming.Values.Distinct().Skip(1).Any();
                if (phis.ContainsKey(key) != needPhi)
                    throw new InvalidDataException("Memory phi presence differs from the exact incoming versions.");
                if (phis.TryGetValue(key, out BehavioralMemoryPhi? phi))
                {
                    if (pred.Count < 2 || phi.OutputVersion != current || Source(current) != "mem_phi_" + block.Id ||
                        !definitions.Add(current) || !pred.SetEquals(phi.IncomingByPredecessor.Keys) ||
                        incoming.Any(row => phi.IncomingByPredecessor[row.Key] != row.Value))
                        throw new InvalidDataException("Memory phi must bind every exact predecessor exit version.");
                }
                else if (block.Id == body.EntryBlock
                    ? pred.Count != 0 || current != target.CurrentVersion
                    : pred.Count == 0 || incoming.Values.Any(version => version != current))
                    throw new InvalidDataException("Memory entry version differs from its predecessor versions.");

                int sequence = 0;
                foreach (BehavioralMemoryOperation? effect in effects[key])
                {
                    if (effect.InputVersion != current)
                        throw new InvalidDataException("Memory effect input version differs from the active version.");
                    if (effect is BehavioralMemoryWriteOperation write)
                    {
                        if (!definitions.Add(write.OutputVersion) ||
                            !TransactionInvocationPath.MatchesWrite(Source(write.OutputVersion), block.Id, sequence))
                            throw new InvalidDataException("Memory write must define its own source SSA version.");
                        current = write.OutputVersion;
                    }
                    sequence++;
                }
                if (current != state.ExitVersion)
                    throw new InvalidDataException("Memory exit version differs from the last executed effect.");
            }
            if (!definitions.SetEquals(identities.Keys.Where(id => id.TargetId == target.Id).Select(id => id.Version)))
                throw new InvalidDataException("Transaction memory has missing or orphan version definitions.");
        }
        Dictionary<string, TransactionBlockOrder> orders = TransactionFrames.Validate(boundary, predecessors, token);
        var ranges = BehavioralStateSnapshotTransitionInterpreter.CheckTransactionAddresses(boundary, token, out var guards);
        foreach (BehavioralFunctionBodyBlock block in body.Blocks)
            orders[block.Id] = orders[block.Id] with { AddressRanges = ranges, GuardSelectors = guards };
        return orders;
    }
}
