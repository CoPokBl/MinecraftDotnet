using Minecraft.Data.Entities;
using Minecraft.Data.Generated;

namespace ManagedServer.Entities.Types.Equine;

/// <summary>
/// Vanilla's <c>TraderLlama</c>. Its despawn timer and its defence of a wandering trader are left out:
/// nothing here leashes it to one.
/// </summary>
public class TraderLlama(IEntityType? type = null) : Llama(type ?? EntityType.TraderLlama) {
    protected override Llama MakeNewLlama() => new TraderLlama(Type);
}
