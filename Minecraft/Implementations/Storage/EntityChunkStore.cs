using Minecraft.Data.Generated;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace Minecraft.Implementations.Storage;

/// <summary>
/// The entities saved for each chunk, vanilla's <c>EntityStorage</c>: one compound per chunk holding
/// <c>DataVersion</c>, <c>Position</c> as a two int array, and the <c>Entities</c> list.
/// </summary>
/// <remarks>
/// Kept apart from the terrain, as vanilla keeps it in <c>entities/</c> beside <c>region/</c>, because
/// the two are saved on different terms: a chunk's blocks only when something wrote them, its entities
/// whenever any of them could have moved. Over an <c>AnvilRegionBlobStore</c> this is a directory a
/// vanilla server reads as its own.
/// <p/>
/// A chunk with no entities is deleted rather than written empty, which is <c>IOWorker.STORE_EMPTY</c>.
/// </remarks>
public sealed class EntityChunkStore(IChunkBlobStore blobs) : IDisposable {
    public IChunkBlobStore Blobs { get; } = blobs;

    /// <summary>The stored entities of a chunk, or false when nothing is stored there.</summary>
    /// <exception cref="InvalidDataException">The stored data is not an entity chunk for this position.</exception>
    public bool TryRead(Vec2<int> pos, out IReadOnlyList<CompoundTag> entities) {
        entities = [];
        if (!Blobs.TryRead(pos, out byte[] data)) {
            return false;
        }

        CompoundTag root = NbtRoot.Parse(data);
        if (root["Position"] is ArrayTag<int> position && position.Values.Length == 2
            && (position.Values[0] != pos.X || position.Values[1] != pos.Y)) {
            throw new InvalidDataException(
                $"The entity chunk stored at {pos.X}, {pos.Y} says it is {position.Values[0]}, {position.Values[1]}.");
        }

        if (root["Entities"] is ListTag list) {
            entities = list.Tags.ToArray().Select(tag => tag.GetCompound()).ToArray();
        }

        return true;
    }

    /// <summary>Replaces what is stored for a chunk, deleting it when there is nothing to store.</summary>
    public void Write(Vec2<int> pos, IReadOnlyList<CompoundTag> entities) {
        if (entities.Count == 0) {
            Blobs.Delete(pos);
            return;
        }

        CompoundTag root = new(
            ("DataVersion", new IntegerTag(GameVersion.DataVersion)),
            ("Position", new ArrayTag<int>(pos.X, pos.Y)),
            ("Entities", new ListTag(entities.Cast<INbtTag>().ToArray())));
        Blobs.Write(pos, NbtRoot.Serialise(root));
    }

    public void Flush() => Blobs.Flush();

    public IEnumerable<Vec2<int>> EnumerateChunks() => Blobs.EnumerateChunks();

    public void Dispose() => Blobs.Dispose();
}
