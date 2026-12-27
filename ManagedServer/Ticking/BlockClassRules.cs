using System.Collections.Concurrent;
using ManagedServer.Features;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Ticking;

/// <summary>A rule that speaks for one vanilla block class and everything that inherits from it.</summary>
public interface IBlockClassRule {
    /// <summary>
    /// The vanilla class this transcribes. Resolution walks the block's class chain from
    /// <c>BlockClasses</c> nearest first, which is Java's own virtual dispatch.
    /// </summary>
    public BlockClass VanillaClass { get; }
}

/// <summary>
/// Which rule speaks for which block, for one kind of hook. Built exactly as
/// <see cref="Placement.BlockPlacementRules"/> is: one per server, starting <b>empty</b>, resolved
/// nearest class first, the narrowest scope winning and then the most recent registration, so a
/// consumer's rule shadows ours for as long as it is registered.
/// </summary>
public class BlockClassRules<TRule> where TRule : class, IBlockClassRule {
    private readonly List<Entry> _entries = [];
    private Entry[] _snapshot = [];
    private ConcurrentDictionary<Identifier, TRule?> _resolved = new();
    private ConcurrentDictionary<(World World, Identifier Block), TRule?> _resolvedPerWorld = new();
    private int _scopedRules;

    /// <summary>
    /// Bumped on every change, so a cache built from these rules can tell it is stale without being
    /// told.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>Adds a rule and returns the action that takes it back off.</summary>
    public Action Add(TRule rule, IFeatureScope? scope = null) {
        Entry entry = new(rule, scope is ManagedMinecraftServer ? null : scope);
        lock (_entries) {
            _entries.Add(entry);
            Refresh();
        }

        return () => {
            lock (_entries) {
                if (_entries.Remove(entry)) {
                    Refresh();
                }
            }
        };
    }

    private void Refresh() {
        _snapshot = _entries.ToArray();
        _scopedRules = _entries.Count(e => e.Scope is not null);
        _resolved = new ConcurrentDictionary<Identifier, TRule?>();
        _resolvedPerWorld = new ConcurrentDictionary<(World, Identifier), TRule?>();
        Version++;
    }

    /// <summary>The rule for a block in a world, or null when nothing speaks for it.</summary>
    public TRule? For(IBlock block, World world) {
        return _scopedRules == 0
            ? _resolved.GetOrAdd(block.Identifier, id => Resolve(id, null))
            : _resolvedPerWorld.GetOrAdd((world, block.Identifier), key => Resolve(key.Block, key.World));
    }

    /// <summary>Whether any rule registered is scoped narrower than the server.</summary>
    public bool HasScopedRules => _scopedRules != 0;

    private TRule? Resolve(Identifier block, World? world) {
        Entry[] entries = _snapshot;
        foreach (BlockClass className in BlockClasses.Of(block)) {
            if (world is not null) {
                for (int i = entries.Length - 1; i >= 0; i--) {
                    if (entries[i].Rule.VanillaClass == className && entries[i].Scope is not null
                        && ReferenceEquals(entries[i].Scope, world)) {
                        return entries[i].Rule;
                    }
                }
            }

            for (int i = entries.Length - 1; i >= 0; i--) {
                if (entries[i].Rule.VanillaClass == className && entries[i].Scope is null) {
                    return entries[i].Rule;
                }
            }
        }

        return null;
    }

    /// <summary>Takes a rule back off. False if it was not there.</summary>
    public bool Remove(TRule rule) {
        lock (_entries) {
            int at = _entries.FindIndex(e => ReferenceEquals(e.Rule, rule));
            if (at < 0) {
                return false;
            }

            _entries.RemoveAt(at);
            Refresh();
            return true;
        }
    }

    /// <summary>Takes off every rule speaking for a class, whoever registered it.</summary>
    public int RemoveAll(BlockClass vanillaClass) {
        lock (_entries) {
            int removed = _entries.RemoveAll(e => e.Rule.VanillaClass == vanillaClass);
            if (removed > 0) {
                Refresh();
            }

            return removed;
        }
    }

    /// <summary>Every registered rule, oldest first.</summary>
    public IReadOnlyList<TRule> Registered => _snapshot.Select(e => e.Rule).ToArray();

    public bool IsEmpty => _snapshot.Length == 0;

    private record Entry(TRule Rule, IFeatureScope? Scope);
}
