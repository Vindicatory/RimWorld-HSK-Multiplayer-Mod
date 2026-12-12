using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace HskLab;

internal static class HarmonyCompatibility
{
    // Optional parameters are emitted at the call site. An older Harmony can have
    // the same method name but lack the overload selected by the build package.
    internal static void Validate(string client, string runtime)
    {
        using var runtimeFile = File.OpenRead(runtime);
        using var runtimeImage = new PEReader(runtimeFile);
        var library = runtimeImage.GetMetadataReader();
        var methods = new HashSet<string>();
        foreach (var handle in library.TypeDefinitions)
        {
            var type = library.GetTypeDefinition(handle);
            if (library.GetString(type.Namespace) != "HarmonyLib") continue;
            foreach (var methodHandle in type.GetMethods())
            {
                var method = library.GetMethodDefinition(methodHandle);
                methods.Add(Key(library, type.Name, method.Name, method.Signature));
            }
        }

        using var clientFile = File.OpenRead(client);
        using var clientImage = new PEReader(clientFile);
        var assembly = clientImage.GetMetadataReader();
        foreach (var handle in assembly.MemberReferences)
        {
            var member = assembly.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference || member.GetKind() != MemberReferenceKind.Method)
                continue;
            var type = assembly.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (assembly.GetString(type.Namespace) != "HarmonyLib" || type.ResolutionScope.Kind != HandleKind.AssemblyReference)
                continue;
            var reference = assembly.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope);
            if (assembly.GetString(reference.Name) != "0Harmony") continue;
            string key = Key(assembly, type.Name, member.Name, member.Signature);
            if (!methods.Contains(key))
                throw new InvalidDataException($"HSK Harmony lacks {key} required by {client}.");
        }
    }

    private static string Key(MetadataReader metadata, StringHandle type, StringHandle name, BlobHandle signature)
    {
        var reader = metadata.GetBlobReader(signature);
        var header = reader.ReadSignatureHeader();
        int genericCount = header.IsGeneric ? reader.ReadCompressedInteger() : 0;
        int parameterCount = reader.ReadCompressedInteger();
        return $"{metadata.GetString(type)}.{metadata.GetString(name)} (generic arguments {genericCount}, parameters {parameterCount})";
    }
}
