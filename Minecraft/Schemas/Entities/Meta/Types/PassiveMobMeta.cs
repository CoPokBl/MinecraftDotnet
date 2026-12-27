namespace Minecraft.Schemas.Entities.Meta.Types;

// The synched data of the passive mobs, at the indices the generated EntityDataFields gives each class.

public record FishMeta(bool? FromBucket = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (FishMeta)base.LoadFields(container) with {
            FromBucket = container.GetValue<bool>(16)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(16, MetaFieldType.Boolean, FromBucket);
    }
}

public record PufferfishMeta(int? PuffState = null) : FishMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (PufferfishMeta)base.LoadFields(container) with {
            PuffState = container.GetValue<int>(17)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(17, MetaFieldType.VarInt, PuffState);
    }
}

public record SalmonMeta(int? SalmonType = null) : FishMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (SalmonMeta)base.LoadFields(container) with {
            SalmonType = container.GetValue<int>(17)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(17, MetaFieldType.VarInt, SalmonType);
    }
}

public record TropicalFishMeta(int? PackedVariant = null) : FishMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (TropicalFishMeta)base.LoadFields(container) with {
            PackedVariant = container.GetValue<int>(17)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(17, MetaFieldType.VarInt, PackedVariant);
    }
}

public record GlowSquidMeta(int? DarkTicksRemaining = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (GlowSquidMeta)base.LoadFields(container) with {
            DarkTicksRemaining = container.GetValue<int>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, DarkTicksRemaining);
    }
}

public record DolphinMeta(bool? GotFish = null, int? Moistness = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (DolphinMeta)base.LoadFields(container) with {
            GotFish = container.GetValue<bool>(18),
            Moistness = container.GetValue<int>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Boolean, GotFish)
            .WithField(19, MetaFieldType.VarInt, Moistness);
    }
}

public record BatMeta(sbyte? BatFlags = null) : MobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (BatMeta)base.LoadFields(container) with {
            BatFlags = container.GetValue<sbyte>(16)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(16, MetaFieldType.Byte, BatFlags);
    }
}

public record RabbitMeta(int? RabbitType = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (RabbitMeta)base.LoadFields(container) with {
            RabbitType = container.GetValue<int>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, RabbitType);
    }
}

public record FoxMeta(int? FoxType = null, sbyte? FoxFlags = null, Optional<Guid>? TrustedFirst = null, Optional<Guid>? TrustedSecond = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (FoxMeta)base.LoadFields(container) with {
            FoxType = container.GetValue<int>(18),
            FoxFlags = container.GetValue<sbyte>(19),
            TrustedFirst = container.GetValue<Optional<Guid>>(20),
            TrustedSecond = container.GetValue<Optional<Guid>>(21)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, FoxType)
            .WithField(19, MetaFieldType.Byte, FoxFlags)
            .WithField(20, MetaFieldType.OptionalLivingEntityReference, TrustedFirst)
            .WithField(21, MetaFieldType.OptionalLivingEntityReference, TrustedSecond);
    }
}

public record PolarBearMeta(bool? Standing = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (PolarBearMeta)base.LoadFields(container) with {
            Standing = container.GetValue<bool>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Boolean, Standing);
    }
}

public record PandaMeta(int? UnhappyCounter = null, int? SneezeCounter = null, int? EatCounter = null, sbyte? MainGene = null, sbyte? HiddenGene = null, sbyte? PandaFlags = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (PandaMeta)base.LoadFields(container) with {
            UnhappyCounter = container.GetValue<int>(18),
            SneezeCounter = container.GetValue<int>(19),
            EatCounter = container.GetValue<int>(20),
            MainGene = container.GetValue<sbyte>(21),
            HiddenGene = container.GetValue<sbyte>(22),
            PandaFlags = container.GetValue<sbyte>(23)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, UnhappyCounter)
            .WithField(19, MetaFieldType.VarInt, SneezeCounter)
            .WithField(20, MetaFieldType.VarInt, EatCounter)
            .WithField(21, MetaFieldType.Byte, MainGene)
            .WithField(22, MetaFieldType.Byte, HiddenGene)
            .WithField(23, MetaFieldType.Byte, PandaFlags);
    }
}

public record TurtleMeta(bool? HasEgg = null, bool? LayingEgg = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (TurtleMeta)base.LoadFields(container) with {
            HasEgg = container.GetValue<bool>(18),
            LayingEgg = container.GetValue<bool>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Boolean, HasEgg)
            .WithField(19, MetaFieldType.Boolean, LayingEgg);
    }
}

public record MooshroomMeta(int? MooshroomType = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (MooshroomMeta)base.LoadFields(container) with {
            MooshroomType = container.GetValue<int>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, MooshroomType);
    }
}

public record OcelotMeta(bool? Trusting = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (OcelotMeta)base.LoadFields(container) with {
            Trusting = container.GetValue<bool>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Boolean, Trusting);
    }
}

public record TamableMeta(sbyte? TameFlags = null, Optional<Guid>? Owner = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (TamableMeta)base.LoadFields(container) with {
            TameFlags = container.GetValue<sbyte>(18),
            Owner = container.GetValue<Optional<Guid>>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Byte, TameFlags)
            .WithField(19, MetaFieldType.OptionalLivingEntityReference, Owner);
    }
}

public record WolfMeta(bool? Interested = null, int? CollarColor = null, long? AngerEndTime = null, int? WolfVariant = null, int? WolfSoundVariant = null) : TamableMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (WolfMeta)base.LoadFields(container) with {
            Interested = container.GetValue<bool>(20),
            CollarColor = container.GetValue<int>(21),
            AngerEndTime = container.GetValue<long>(22),
            WolfVariant = container.GetValue<int>(23),
            WolfSoundVariant = container.GetValue<int>(24)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(20, MetaFieldType.Boolean, Interested)
            .WithField(21, MetaFieldType.VarInt, CollarColor)
            .WithField(22, MetaFieldType.VarLong, AngerEndTime)
            .WithField(23, MetaFieldType.WolfVariant, WolfVariant)
            .WithField(24, MetaFieldType.WolfSoundVariant, WolfSoundVariant);
    }
}

public record CatMeta(int? CatVariant = null, bool? Lying = null, bool? RelaxStateOne = null, int? CollarColor = null, int? CatSoundVariant = null) : TamableMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (CatMeta)base.LoadFields(container) with {
            CatVariant = container.GetValue<int>(20),
            Lying = container.GetValue<bool>(21),
            RelaxStateOne = container.GetValue<bool>(22),
            CollarColor = container.GetValue<int>(23),
            CatSoundVariant = container.GetValue<int>(24)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(20, MetaFieldType.CatVariant, CatVariant)
            .WithField(21, MetaFieldType.Boolean, Lying)
            .WithField(22, MetaFieldType.Boolean, RelaxStateOne)
            .WithField(23, MetaFieldType.VarInt, CollarColor)
            .WithField(24, MetaFieldType.CatSoundVariant, CatSoundVariant);
    }
}

public record ParrotMeta(int? ParrotVariant = null) : TamableMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ParrotMeta)base.LoadFields(container) with {
            ParrotVariant = container.GetValue<int>(20)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(20, MetaFieldType.VarInt, ParrotVariant);
    }
}

public record AbstractHorseMeta(sbyte? HorseFlags = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (AbstractHorseMeta)base.LoadFields(container) with {
            HorseFlags = container.GetValue<sbyte>(18)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.Byte, HorseFlags);
    }
}

public record HorseMeta(int? PackedVariant = null) : AbstractHorseMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (HorseMeta)base.LoadFields(container) with {
            PackedVariant = container.GetValue<int>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(19, MetaFieldType.VarInt, PackedVariant);
    }
}

public record ChestedHorseMeta(bool? HasChest = null) : AbstractHorseMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (ChestedHorseMeta)base.LoadFields(container) with {
            HasChest = container.GetValue<bool>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(19, MetaFieldType.Boolean, HasChest);
    }
}

public record LlamaMeta(int? Strength = null, int? LlamaVariant = null) : ChestedHorseMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (LlamaMeta)base.LoadFields(container) with {
            Strength = container.GetValue<int>(20),
            LlamaVariant = container.GetValue<int>(21)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(20, MetaFieldType.VarInt, Strength)
            .WithField(21, MetaFieldType.VarInt, LlamaVariant);
    }
}

public record StriderMeta(int? BoostTime = null, bool? Suffocating = null) : AgeableMobMeta {
    public override EntityMeta LoadFields(EntityMetaContainer container) {
        return (StriderMeta)base.LoadFields(container) with {
            BoostTime = container.GetValue<int>(18),
            Suffocating = container.GetValue<bool>(19)
        };
    }

    public override EntityMetaContainer CreateContainer() {
        return base.CreateContainer()
            .WithField(18, MetaFieldType.VarInt, BoostTime)
            .WithField(19, MetaFieldType.Boolean, Suffocating);
    }
}
