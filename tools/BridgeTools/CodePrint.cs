using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace Ordo.BridgeTools;

// A mod folder's content as one hash, with only the code of the DLLs built here: the same source built in another folder, or with
// only its comments changed, gives other debug information and another module version id, but not another print. The game takes
// these for its results, and tools/common.ps1 compiles this same file to compare them, so it uses nothing of the game's.
public static class CodePrint
{
    public static string OfFolder(
        string root
    )
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => (Path: file, Name: Path.GetRelativePath(root, file).Replace('\\', '/').ToLowerInvariant()))
            .OrderBy(file => file.Name, StringComparer.Ordinal);
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Name + "\n"));
            var bytes = File.ReadAllBytes(file.Path);
            if (!file.Name.EndsWith(".dll") || !AppendCode(hash, bytes))
            {
                hash.AppendData(bytes);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();
    }

    // The method bodies, metadata and resources of a DLL with an embedded PDB, as every build here has. False for any other.
    private static bool AppendCode(
        IncrementalHash hash,
        byte[] bytes
    )
    {
        using var file = new PEReader(new MemoryStream(bytes));
        var headers = file.PEHeaders;
        if (headers.CorHeader == null || file.ReadDebugDirectory().All(entry => entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb))
        {
            return false;
        }

        // The compiler writes the header, the method bodies, the metadata and the resources in that order, then the debug information
        var bodies = headers.CorHeaderStartOffset + 72;
        var start = headers.MetadataStartOffset;
        if (start < bodies)
        {
            return false;
        }

        var metadata = bytes.AsSpan(start, headers.MetadataSize).ToArray();
        var reader = file.GetMetadataReader();
        var module = MetadataTokens.GetHeapOffset(reader.GetModuleDefinition().Mvid);
        Array.Clear(metadata, reader.GetHeapMetadataOffset(HeapIndex.Guid) + (module - 1) * 16, 16);
        // Where the data of array initializers is, which moves with the size of the debug information. Its fields are named by its hash.
        var row = reader.GetTableRowSize(TableIndex.FieldRva);
        for (var i = 0; i < reader.GetTableRowCount(TableIndex.FieldRva); i++)
        {
            Array.Clear(metadata, reader.GetTableMetadataOffset(TableIndex.FieldRva) + i * row, 4);
        }

        hash.AppendData(bytes, bodies, start - bodies);
        hash.AppendData(metadata);
        var resources = headers.CorHeader.ResourcesDirectory;
        if (resources.Size > 0 && headers.TryGetDirectoryOffset(resources, out var offset))
        {
            hash.AppendData(bytes, offset, resources.Size);
        }

        return true;
    }
}
