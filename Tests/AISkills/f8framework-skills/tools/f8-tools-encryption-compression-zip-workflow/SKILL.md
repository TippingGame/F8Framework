---
name: f8-tools-encryption-compression-zip-workflow
description: Use when working with Encryption/Compression/Zip tools — AES encryption, data compression, and ZIP archive management in F8Framework.
---

# Encryption/Compression/Zip Tools Workflow



## Use this skill when

- The task involves data encryption (AES), compression, or ZIP operations.
- The user needs to protect data, compress assets, or handle ZIP archives.

## Path resolution

1. Source files:
   - Assets/F8Framework/Runtime/Utility/Encryption.cs (~21KB)
   - Assets/F8Framework/Runtime/Utility/Compression.cs (~6KB)
   - Assets/F8Framework/Runtime/Utility/ZipHelper.cs (~12KB)

## Sources of truth

- Source files: Encryption.cs, Compression.cs, ZipHelper.cs in Runtime/Utility
- Third-party: ICSharpCode.SharpZipLib (built-in)

## Key capabilities

### Encryption (Encryption.cs)
- `OptimizedAES` — AES-256 encryption/decryption
- Key and IV management
- Random IV generation (null IV = random)
- Used by StorageManager for local data encryption
- Used by AssetManager for AB encryption

```csharp
// Import F8Framework.Core. The application supplies keyMaterial and plainBytes.
var aes = new Util.OptimizedAES(keyMaterial, iv: null);
byte[] encrypted = Util.Encryption.AES_Encrypt(plainBytes, aes);
byte[] decrypted = Util.Encryption.AES_Decrypt(encrypted, aes);
```

### Compression (Compression.cs)
- Data compression/decompression
- `Util.Compression.CompressBytes` prepends a 4-byte length to a GZip stream. Pair with `DecompressBytes`. `CompressString` / `DecompressString` also apply Base64. Use a ZIP archive for file sharing.
- Used for reducing data transmission size

### Zip (ZipHelper.cs)
- ZIP archive creation and extraction
- File-level ZIP operations
- `Util.ZipHelper.Zip(new[] { sourceFile }, archivePath)` and `Util.ZipHelper.UnZipFile(archivePath, destinationFolder)` return success flags. Create the parent directory and choose a fresh archive path because Zip removes a pre-existing archive. Verify extracted contents in an isolated temporary directory.
- Based on ICSharpCode.SharpZipLib

## Workflow

1. For encryption: create `OptimizedAES` instance with key.
2. Use `Util.Compression` static methods for trusted payloads.
3. Use `Util.ZipHelper` for archives. Check success, extracted filenames and bytes before reporting the result.
4. Storage module uses encryption automatically when configured.
5. No module initialization needed — pure utility classes.

## Common error handling

| Error | Cause | Solution |
|-------|-------|----------|
| Decryption fails | Key mismatch | Ensure same key across encrypt/decrypt |
| ZIP extraction fails | Corrupt archive | Verify ZIP integrity before extraction |
| Compression ratio poor | Already compressed data | Check if data is already compressed |

## Output checklist

- Encryption/compression/ZIP method selected.
- For encryption only, supply key material at runtime. Avoid hard-coded keys in the sample project.
- Error handling for crypto/IO failures.
