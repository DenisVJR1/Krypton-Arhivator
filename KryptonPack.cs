using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;

namespace KryptonArchiver
{
    public static class KryptonPack
    {
        private const uint KeyValidationMask = 0xA5A55A5A;

        /// <summary>
        /// Запакувати папку в унікальний обфускований та захищений архів .kpak
        /// </summary>
        public static void Pack(string sourceDirectory, string archiveFilePath, uint obfuscationKey = 0xDEADC0DE, Action<string> log = null)
        {
            if (!Directory.Exists(sourceDirectory))
                throw new DirectoryNotFoundException("Вказану папку не знайдено: " + sourceDirectory);

            string[] files = Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories);

            using (var archiveStream = new FileStream(archiveFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(archiveStream, Encoding.UTF8))
            {
                Guid archiveGuid = Guid.NewGuid();
                uint encryptedValidationMarker = obfuscationKey ^ KeyValidationMask;

                writer.Write(KryptonHeader.ExpectedMagicNumber);  // Магічне число "KPAK"
                writer.Write(KryptonHeader.CurrentVersion);       // Версія
                writer.Write(archiveGuid.ToByteArray());          // 16 байтів унікального ID архіву
                writer.Write(encryptedValidationMarker);          // Маркер перевірки ключа
                writer.Write(files.Length);                       // Кількість файлів
                writer.Write(KryptonHeader.CreatorSignature);     // Сигнатура розробника

                using (var sha256 = SHA256.Create())
                {
                    foreach (var filePath in files)
                    {
                        string relativePath = GetRelativePath(sourceDirectory, filePath);
                        if (log != null) log("📦 Packing: " + relativePath);
                        
                        var fileInfo = new FileInfo(filePath);
                        long originalSize = fileInfo.Length;

                        byte[] fileHash;
                        byte[] compressedData;

                        using (var sourceFileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read))
                        {
                            fileHash = sha256.ComputeHash(sourceFileStream);
                            sourceFileStream.Position = 0;

                            using (var tempMemoryStream = new MemoryStream())
                            {
                                using (var compressionStream = new DeflateStream(tempMemoryStream, CompressionMode.Compress, true))
                                {
                                    sourceFileStream.CopyTo(compressionStream);
                                }
                                compressedData = tempMemoryStream.ToArray();
                            }
                        }

                        byte[] pathBytes = Encoding.UTF8.GetBytes(relativePath);
                        byte[] obfuscatedPath = ApplyXor(pathBytes, obfuscationKey);

                        byte[] originalSizeBytes = BitConverter.GetBytes(originalSize);
                        byte[] obfuscatedOriginalSize = ApplyXor(originalSizeBytes, obfuscationKey);

                        byte[] compressedSizeBytes = BitConverter.GetBytes((long)compressedData.Length);
                        byte[] obfuscatedCompressedSize = ApplyXor(compressedSizeBytes, obfuscationKey);

                        byte[] obfuscatedHash = ApplyXor(fileHash, obfuscationKey);

                        writer.Write(obfuscatedPath.Length);      
                        writer.Write(obfuscatedPath);             

                        writer.Write(obfuscatedOriginalSize);     
                        writer.Write(obfuscatedCompressedSize);   
                        writer.Write(obfuscatedHash);             

                        writer.Write(compressedData);
                    }
                }
            }
        }

        /// <summary>
        /// Розпакувати унікальний архів .kpak із обов'язковою перевіркою введеного користувачем ключа
        /// </summary>
        public static void Unpack(string archiveFilePath, string targetDirectory, uint userKey, Action<string> log = null)
        {
            if (!File.Exists(archiveFilePath))
                throw new FileNotFoundException("Файл архіву не знайдено: " + archiveFilePath);

            Directory.CreateDirectory(targetDirectory);

            using (var archiveStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(archiveStream, Encoding.UTF8))
            {
                uint magic = reader.ReadUInt32();
                if (magic != KryptonHeader.ExpectedMagicNumber)
                    throw new InvalidDataException("Помилка верифікації! Файл пошкоджений або не є архівом Krypton.");

                ushort version = reader.ReadUInt16();
                if (version > KryptonHeader.CurrentVersion)
                    throw new NotSupportedException("Версія архіву " + version + " новіша за підтримувану.");

                byte[] guidBytes = reader.ReadBytes(16);
                Guid archiveGuid = new Guid(guidBytes);

                uint encryptedValidationMarker = reader.ReadUInt32();
                uint expectedKey = encryptedValidationMarker ^ KeyValidationMask;

                if (userKey != expectedKey)
                    throw new CryptographicException("Неправильний ключ дешифрування! Доступ заблоковано.");

                int fileCount = reader.ReadInt32();
                string signature = reader.ReadString();

                Action<string> safeLog = log ?? Console.WriteLine;
                safeLog("[Krypton Engine] Ключ успішно підтверджено. Декодування даних...");

                using (var sha256 = SHA256.Create())
                {
                    for (int i = 0; i < fileCount; i++)
                    {
                        int pathLength = reader.ReadInt32();
                        byte[] obfuscatedPath = reader.ReadBytes(pathLength);
                        byte[] pathBytes = ApplyXor(obfuscatedPath, userKey);
                        string relativePath = Encoding.UTF8.GetString(pathBytes);

                        byte[] obfuscatedOriginalSize = reader.ReadBytes(8);
                        byte[] originalSizeBytes = ApplyXor(obfuscatedOriginalSize, userKey);
                        long originalSize = BitConverter.ToInt64(originalSizeBytes, 0);

                        byte[] obfuscatedCompressedSize = reader.ReadBytes(8);
                        byte[] compressedSizeBytes = ApplyXor(obfuscatedCompressedSize, userKey);
                        long compressedSize = BitConverter.ToInt64(compressedSizeBytes, 0);

                        byte[] obfuscatedHash = reader.ReadBytes(32);
                        byte[] expectedHash = ApplyXor(obfuscatedHash, userKey);

                        byte[] compressedData = reader.ReadBytes((int)compressedSize);

                        string destinationPath = Path.Combine(targetDirectory, relativePath);
                        string destinationDir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrEmpty(destinationDir)) Directory.CreateDirectory(destinationDir);

                        byte[] decompressedData;
                        using (var compressedStream = new MemoryStream(compressedData))
                        using (var decompressionStream = new DeflateStream(compressedStream, CompressionMode.Decompress))
                        using (var tempOutStream = new MemoryStream())
                        {
                            decompressionStream.CopyTo(tempOutStream);
                            decompressedData = tempOutStream.ToArray();
                        }

                        if (decompressedData.Length != originalSize)
                            throw new InvalidDataException("Файл '" + relativePath + "' пошкоджено! Розміри не збігаються.");

                        byte[] actualHash = sha256.ComputeHash(decompressedData);
                        if (!CompareHashes(expectedHash, actualHash))
                            throw new CryptographicException("Файл '" + relativePath + "' не пройшов перевірку SHA256!");

                        File.WriteAllBytes(destinationPath, decompressedData);
                    }
                }
            }
        }

        /// <summary>
        /// Зчитування списку метаданих файлів із валідацією ключа (для відображення у провіднику)
        /// </summary>
        public static List<KryptonFileEntry> ReadArchiveMetadata(string archiveFilePath, uint userKey)
        {
            var entries = new List<KryptonFileEntry>();
            using (var archiveStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(archiveStream, Encoding.UTF8))
            {
                uint magic = reader.ReadUInt32();
                if (magic != KryptonHeader.ExpectedMagicNumber)
                    throw new InvalidDataException("Помилка верифікації магічного числа .kpak.");

                ushort version = reader.ReadUInt16();
                byte[] guidBytes = reader.ReadBytes(16);

                uint encryptedValidationMarker = reader.ReadUInt32();
                uint expectedKey = encryptedValidationMarker ^ KeyValidationMask;

                if (userKey != expectedKey)
                    throw new CryptographicException("Критична помилка: Вказано невірний XOR-ключ для монтування архіву.");

                int fileCount = reader.ReadInt32();
                string signature = reader.ReadString();

                for (int i = 0; i < fileCount; i++)
                {
                    int pathLength = reader.ReadInt32();
                    byte[] obfuscatedPath = reader.ReadBytes(pathLength);
                    byte[] pathBytes = ApplyXor(obfuscatedPath, userKey);
                    string relativePath = Encoding.UTF8.GetString(pathBytes);

                    byte[] obfuscatedOriginalSize = reader.ReadBytes(8);
                    byte[] originalSizeBytes = ApplyXor(obfuscatedOriginalSize, userKey);
                    long originalSize = BitConverter.ToInt64(originalSizeBytes, 0);

                    byte[] obfuscatedCompressedSize = reader.ReadBytes(8);
                    byte[] compressedSizeBytes = ApplyXor(obfuscatedCompressedSize, userKey);
                    long compressedSize = BitConverter.ToInt64(compressedSizeBytes, 0);

                    byte[] obfuscatedHash = reader.ReadBytes(32);
                    byte[] expectedHash = ApplyXor(obfuscatedHash, userKey);

                    archiveStream.Seek(compressedSize, SeekOrigin.Current);

                    entries.Add(new KryptonFileEntry
                    {
                        RelativePath = relativePath,
                        OriginalSize = originalSize,
                        CompressedSize = compressedSize,
                        Sha256Hash = expectedHash
                    });
                }
            }
            return entries;
        }

        /// <summary>
        /// Селективне розпакування лише обраних файлів з обов'язковою перевіркою введеного ключа
        /// </summary>
        public static void UnpackSelected(string archiveFilePath, string targetDirectory, List<string> filesToExtract, uint userKey, Action<string> log = null)
        {
            if (!File.Exists(archiveFilePath))
                throw new FileNotFoundException("Файл архіву не знайдено: " + archiveFilePath);

            Directory.CreateDirectory(targetDirectory);

            using (var archiveStream = new FileStream(archiveFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(archiveStream, Encoding.UTF8))
            {
                uint magic = reader.ReadUInt32();
                if (magic != KryptonHeader.ExpectedMagicNumber)
                    throw new InvalidDataException("Помилка верифікації! Невірний формат файлу .kpak.");

                ushort version = reader.ReadUInt16();
                byte[] guidBytes = reader.ReadBytes(16);
                
                uint encryptedValidationMarker = reader.ReadUInt32();
                uint expectedKey = encryptedValidationMarker ^ KeyValidationMask;

                if (userKey != expectedKey)
                    throw new CryptographicException("Доступ відхилено: Неправильний ключ для ізольованого витягування.");

                int fileCount = reader.ReadInt32();
                string signature = reader.ReadString();

                using (var sha256 = SHA256.Create())
                {
                    for (int i = 0; i < fileCount; i++)
                    {
                        int pathLength = reader.ReadInt32();
                        byte[] obfuscatedPath = reader.ReadBytes(pathLength);
                        byte[] pathBytes = ApplyXor(obfuscatedPath, userKey);
                        string relativePath = Encoding.UTF8.GetString(pathBytes);

                        byte[] obfuscatedOriginalSize = reader.ReadBytes(8);
                        byte[] originalSizeBytes = ApplyXor(obfuscatedOriginalSize, userKey);
                        long originalSize = BitConverter.ToInt64(originalSizeBytes, 0);

                        byte[] obfuscatedCompressedSize = reader.ReadBytes(8);
                        byte[] compressedSizeBytes = ApplyXor(obfuscatedCompressedSize, userKey);
                        long compressedSize = BitConverter.ToInt64(compressedSizeBytes, 0);

                        byte[] obfuscatedHash = reader.ReadBytes(32);
                        byte[] expectedHash = ApplyXor(obfuscatedHash, userKey);

                        if (filesToExtract.Contains(relativePath))
                        {
                            byte[] compressedData = reader.ReadBytes((int)compressedSize);

                            string destinationPath = Path.Combine(targetDirectory, relativePath);
                            string destinationDir = Path.GetDirectoryName(destinationPath);
                            if (!string.IsNullOrEmpty(destinationDir)) Directory.CreateDirectory(destinationDir);

                            byte[] decompressedData;
                            using (var compressedStream = new MemoryStream(compressedData))
                            using (var decompressionStream = new DeflateStream(compressedStream, CompressionMode.Decompress))
                            using (var tempOutStream = new MemoryStream())
                            {
                                decompressionStream.CopyTo(tempOutStream);
                                decompressedData = tempOutStream.ToArray();
                            }

                            if (decompressedData.Length != originalSize)
                                throw new InvalidDataException("Файл '" + relativePath + "' пошкоджено!");

                            byte[] actualHash = sha256.ComputeHash(decompressedData);
                            if (!CompareHashes(expectedHash, actualHash))
                                throw new CryptographicException("Файл '" + relativePath + "' не пройшов перевірку SHA256!");

                            File.WriteAllBytes(destinationPath, decompressedData);
                        }
                        else
                        {
                            archiveStream.Seek(compressedSize, SeekOrigin.Current);
                        }
                    }
                }
            }
        }

        private static byte[] ApplyXor(byte[] data, uint key)
        {
            byte[] keyBytes = BitConverter.GetBytes(key);
            byte[] result = new byte[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                result[i] = (byte)(data[i] ^ keyBytes[i % keyBytes.Length]);
            }
            return result;
        }

        private static bool CompareHashes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static string GetRelativePath(string basePath, string fullPath)
        {
            if (string.IsNullOrEmpty(basePath)) return fullPath;

            string baseFolder = Path.GetFullPath(basePath);
            if (!baseFolder.EndsWith(Path.DirectorySeparatorChar.ToString()))
            {
                baseFolder += Path.DirectorySeparatorChar;
            }

            Uri baseUri = new Uri(baseFolder);
            Uri fullUri = new Uri(Path.GetFullPath(fullPath));

            Uri relativeUri = baseUri.MakeRelativeUri(fullUri);
            string relativePath = Uri.UnescapeDataString(relativeUri.ToString());

            return relativePath.Replace('/', Path.DirectorySeparatorChar);
        }
    }
}