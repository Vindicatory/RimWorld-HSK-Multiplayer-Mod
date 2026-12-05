using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private sealed record MethodDetails(IReadOnlyList<Instruction> Instructions, IReadOnlyList<string> Attributes,
        bool HasExceptionHandlers, bool OverridesVirtualMethod, bool AbstractType);

    private readonly record struct Instruction(int Offset, OpCode Code, int Value = 0, object? Symbol = null)
    {
        public bool IsCall => Code == OpCodes.Call || Code == OpCodes.Callvirt || Code == OpCodes.Newobj;
        public bool IsMethodPointer => Code == OpCodes.Ldftn || Code == OpCodes.Ldvirtftn;
    }

    private sealed record FieldUse(string Type, string Name, string FieldType)
    {
        public string FullName => $"{Type}.{Name}";
    }

    private static Instruction ReadInstruction(MetadataReader metadata, string assembly,
        Dictionary<EntityHandle, FieldUse?> fieldCache, int offset, OpCode code, ref BlobReader il)
    {
        switch (code.OperandType)
        {
            case OperandType.ShortInlineBrTarget:
                int shortDelta = il.ReadSByte();
                return new(offset, code, il.Offset + shortDelta);
            case OperandType.InlineBrTarget:
                int delta = il.ReadInt32();
                return new(offset, code, il.Offset + delta);
            case OperandType.InlineSwitch:
                var targets = new int[il.ReadInt32()];
                for (int i = 0; i < targets.Length; i++)
                    targets[i] = il.ReadInt32();
                for (int i = 0; i < targets.Length; i++)
                    targets[i] += il.Offset;
                return new(offset, code, Symbol: targets);
            case OperandType.InlineVar:
                return new(offset, code, il.ReadUInt16());
            case OperandType.ShortInlineVar:
                return new(offset, code, il.ReadByte());
            case OperandType.InlineString:
                return new(offset, code, Symbol: metadata.GetUserString(MetadataTokens.UserStringHandle(il.ReadInt32() & 0xFFFFFF)));
            case OperandType.InlineField:
                var handle = MetadataTokens.EntityHandle(il.ReadInt32());
                if (!fieldCache.TryGetValue(handle, out var field))
                    fieldCache[handle] = field = ReadField(metadata, assembly, handle);
                return new(offset, code, Symbol: field);
            case OperandType.InlineTok:
                var token = MetadataTokens.EntityHandle(il.ReadInt32());
                if (token.Kind is HandleKind.TypeDefinition or HandleKind.TypeReference or HandleKind.TypeSpecification)
                    return new(offset, code, Symbol: MemberOwner(metadata, assembly, token).Type);
                return new(offset, code, Symbol: ResolveCall(metadata, assembly, token));
            default:
                int size = OperandSize(ref il, code.OperandType);
                il.Offset += size;
                return new(offset, code);
        }
    }

    private static FieldUse? ReadField(MetadataReader metadata, string assembly, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.FieldDefinition)
        {
            var field = metadata.GetFieldDefinition((FieldDefinitionHandle)handle);
            return new(TypeName(metadata, field.GetDeclaringType()), metadata.GetString(field.Name),
                field.DecodeSignature(SignatureNames.Unscoped, null));
        }
        if (handle.Kind == HandleKind.MemberReference)
        {
            var field = metadata.GetMemberReference((MemberReferenceHandle)handle);
            return new(MemberOwner(metadata, assembly, field.Parent).Type, metadata.GetString(field.Name),
                field.DecodeFieldSignature(SignatureNames.Unscoped, null));
        }
        return null;
    }
}
