using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.Serialization;
using FinkFramework.Odin.OdinSerializer;
using FinkFramework.Runtime.Data.JsonConverter;
using FinkFramework.Runtime.Environments;
using FinkFramework.Runtime.Save;
using FinkFramework.Runtime.Settings.Loaders;
using FinkFramework.Runtime.Utils;
using Newtonsoft.Json;
using UnityEngine;
// ReSharper disable InvalidXmlDocComment

namespace FinkFramework.Runtime.Data
{
    /// <summary>
    /// 使用 OdinSerializer 的通用数据存取工具（数据管线与存档分别使用各自模块的 AES 配置）
    /// 提供 Serialize / Deserialize / Encrypt / Decrypt。
    /// </summary>
    public static class DataUtil
    {
        // JSON 配置只读复用，避免每次读写数据时重复创建转换器。
        private static readonly JsonSerializerSettings CachedJsonSettings = CreateJsonSettings();
        private static readonly JsonSerializerSettings SaveJsonSettings =
            SaveSchema.CreateJsonSettings(CreateUnityConverters());
        [ThreadStatic]
        private static JsonSerializer saveJsonSerializer;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type> FindTypeCache = new();

        private static JsonSerializer GetSaveJsonSerializer()
        {
            return saveJsonSerializer ??= JsonSerializer.Create(SaveJsonSettings);
        }
        private static readonly ISerializationPolicy SaveSerializationPolicy =
            new CustomSerializationPolicy(
                "FinkFramework.SaveData",
                true,
                member => member switch
                {
                    FieldInfo field => field.IsPublic && !field.IsStatic && !field.IsInitOnly &&
                                       !field.IsDefined(typeof(NonSerializedAttribute), true) &&
                                       !field.IsDefined(typeof(JsonIgnoreAttribute), true),
                    PropertyInfo property => property.GetIndexParameters().Length == 0 &&
                                             property.GetMethod?.IsPublic == true &&
                                             property.SetMethod?.IsPublic == true &&
                                             !property.IsDefined(typeof(JsonIgnoreAttribute), true),
                    _ => false
                });

        /// <summary>
        /// 将存档对象编码为 JSON UTF-8 或 Odin Binary 字节，并可选择 AES 加密。
        /// 本方法不执行文件 IO、校验或备份；完整存档流程通常应调用 <see cref="SavesManager"/>。
        /// </summary>
        /// <typeparam name="T">存档根类型。</typeparam>
        /// <param name="data">要编码的非空数据。</param>
        /// <param name="format">JSON 或 Binary 编码格式。</param>
        /// <param name="encrypt">是否使用存档配置密码进行 AES 加密。</param>
        /// <returns>编码后的独立字节数组。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> 为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> 不是受支持格式。</exception>
        public static byte[] SerializeSaveValue<T>(
            T data,
            EnvironmentState.DataLoadMode format,
            bool encrypt)
        {
            return SerializeSaveValue(data, format, encrypt, false);
        }

        /// <summary>
        /// 将存档对象编码为字节。处理顺序固定为“序列化 → GZip 压缩 → AES 加密”，
        /// 解码时必须传入完全一致的格式、加密和压缩参数。
        /// </summary>
        /// <typeparam name="T">存档根类型；仅公共字段和公共可读写属性参与存档序列化。</typeparam>
        /// <param name="data">要编码的非空数据。</param>
        /// <param name="format">JSON 或 Binary 编码格式。</param>
        /// <param name="encrypt">是否使用存档配置密码进行 AES 加密。</param>
        /// <param name="compress">是否在加密前使用 GZip 压缩。</param>
        /// <returns>编码、压缩和加密后的独立字节数组。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="data"/> 为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> 不是受支持格式。</exception>
        /// <exception cref="InvalidOperationException">请求加密但存档密码不可用。</exception>
        public static byte[] SerializeSaveValue<T>(
            T data,
            EnvironmentState.DataLoadMode format,
            bool encrypt,
            bool compress)
        {
            byte[] raw = SerializeSaveRaw(data, format);
            return TransformSavePayload(raw, encrypt, compress);
        }

        /// <summary>
        /// 在调用线程冻结并编码存档原始字节（不含压缩与加密），便于后续在后台线程执行压缩和 AES 加密。
        /// </summary>
        internal static byte[] SerializeSaveRaw<T>(
            T data,
            EnvironmentState.DataLoadMode format)
        {
            if (data is null)
                throw new ArgumentNullException(nameof(data));
            ValidateSaveFormat(format);

            if (format == EnvironmentState.DataLoadMode.Json)
            {
                string json = JsonConvert.SerializeObject(data, SaveJsonSettings);
                return new UTF8Encoding(false).GetBytes(json);
            }

            var context = new SerializationContext();
            context.Config.SerializationPolicy = SaveSerializationPolicy;
            context.Config.DebugContext.ErrorHandlingPolicy = ErrorHandlingPolicy.ThrowOnWarningsAndErrors;
            return SerializationUtility.SerializeValue(data, DataFormat.Binary, context);
        }

        /// <summary>
        /// 对存档原始字节依次执行 GZip 压缩与 AES 加密；可在后台线程调用（需显式传入主线程快照的密码）。
        /// </summary>
        internal static byte[] TransformSavePayload(
            byte[] rawBytes,
            bool encrypt,
            bool compress,
            string encryptionPassword = null)
        {
            byte[] bytes = rawBytes;
            if (compress)
                bytes = Compress(bytes);
            if (encrypt)
            {
                string password = !string.IsNullOrEmpty(encryptionPassword)
                    ? encryptionPassword
                    : GetSaveEncryptionPassword();
                bytes = AESEncrypt(bytes, password);
            }

            return bytes;
        }

        /// <summary>
        /// 将未压缩或已解密的存档字节还原为对象。Binary 模式会执行无参构造函数和字段初始化器，
        /// 从而让旧档缺失字段保留当前版本默认值；JSON 模式还会应用 <see cref="FormerSaveNamesAttribute"/>。
        /// </summary>
        /// <typeparam name="T">目标存档根类型。</typeparam>
        /// <param name="data">非空存档字节。</param>
        /// <param name="format">写入时使用的格式。</param>
        /// <param name="encrypted">字节是否经过 AES 加密。</param>
        /// <returns>还原后的强类型实例。</returns>
        /// <exception cref="InvalidDataException"><paramref name="data"/> 为空。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> 不是受支持格式。</exception>
        public static T DeserializeSaveValue<T>(
            byte[] data,
            EnvironmentState.DataLoadMode format,
            bool encrypted)
        {
            return DeserializeSaveValue<T>(data, format, encrypted, false);
        }

        /// <summary>
        /// 将存档字节还原为对象。处理顺序固定为“AES 解密 → GZip 解压 → 反序列化”。
        /// 参数必须与编码时一致，否则会返回格式、解密或解压异常。
        /// </summary>
        /// <typeparam name="T">目标存档根类型。</typeparam>
        /// <param name="data">非空存档字节。</param>
        /// <param name="format">写入时使用的格式。</param>
        /// <param name="encrypted">字节是否经过 AES 加密。</param>
        /// <param name="compressed">解密后的字节是否经过 GZip 压缩。</param>
        /// <returns>还原后的强类型实例。</returns>
        /// <exception cref="InvalidDataException"><paramref name="data"/> 为空或压缩内容无效。</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> 不是受支持格式。</exception>
        /// <exception cref="CryptographicException">密钥不匹配或密文损坏。</exception>
        public static T DeserializeSaveValue<T>(
            byte[] data,
            EnvironmentState.DataLoadMode format,
            bool encrypted,
            bool compressed,
            string encryptionPassword = null)
        {
            if (data == null || data.Length == 0)
                throw new InvalidDataException("存档 Payload 为空。");
            ValidateSaveFormat(format);

            byte[] bytes = encrypted
                ? AESDecrypt(
                    data,
                    !string.IsNullOrEmpty(encryptionPassword)
                        ? encryptionPassword
                        : GetSaveEncryptionPassword())
                : data;
            if (compressed)
                bytes = Decompress(bytes);

            if (format == EnvironmentState.DataLoadMode.Json)
            {
                string json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                Newtonsoft.Json.Linq.JToken normalized = SaveSchema.NormalizeFormerNamesToken<T>(json);

                using var tokenReader = normalized.CreateReader();
                JsonSerializer serializer = GetSaveJsonSerializer();
                if (typeof(T).IsValueType)
                    return serializer.Deserialize<T>(tokenReader);

                T target = SaveSchema.CreateDefault<T>();
                serializer.Populate(tokenReader, target);
                return target;
            }

            var context = new DeserializationContext(
                ConstructedObjectDeserialization.CreateStreamingContext());
            context.Config.SerializationPolicy = SaveSerializationPolicy;
            context.Config.DebugContext.ErrorHandlingPolicy = ErrorHandlingPolicy.ThrowOnWarningsAndErrors;
            return SerializationUtility.DeserializeValue<T>(bytes, DataFormat.Binary, context);
        }

        #region 数据存储

        /// <summary>
        /// 保存对象为二进制文件（基于数据管线加密配置自动判断是否加密）
        /// </summary>
        public static void Save<T>(string path, T data)
        {
            PathUtil.EnsureDirectory(path);

            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (ext == ".json")
            {
                SaveJson(path, data);
                return;
            }

            if (DataSettingsRuntimeLoader.Current.EnableEncryption)
                SaveEncrypted(path, data);
            else
                SavePlain(path, data);
        }

        /// <summary>
        /// 保存数据并在序列化、加密或写盘失败时抛出异常（供需要准确判定成败的导出/保存工具使用）。
        /// </summary>
        internal static void SaveOrThrow<T>(string path, T data)
        {
            PathUtil.EnsureDirectory(path);

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".json")
            {
                string json = JsonConvert.SerializeObject(data, GetJsonSettings());
                File.WriteAllText(path, json);
                return;
            }

            byte[] bytes = SerializationUtility.SerializeValue(data, DataFormat.Binary);
            if (DataSettingsRuntimeLoader.Current.EnableEncryption)
            {
                string password = DataSettingsRuntimeLoader.Current.Password;
                if (string.IsNullOrEmpty(password))
                    throw new InvalidOperationException("数据管线加密密码不能为空。");
                bytes = AESEncrypt(bytes, password);
            }

            File.WriteAllBytes(path, bytes);
        }

        /// <summary>
        /// 不加密 明文保存数据为二进制文件
        /// </summary>
        public static void SavePlain<T>(string path, T data)
        {
            try
            {
                PathUtil.EnsureDirectory(path);
                byte[] bytes = SerializationUtility.SerializeValue(data, DataFormat.Binary);
                File.WriteAllBytes(path, bytes);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"保存明文失败: {path} → {ex.Message}");
            }
        }

        /// <summary>
        /// AES 加密保存数据为二进制文件
        /// </summary>
        public static void SaveEncrypted<T>(string path, T data)
        {
            try
            {
                PathUtil.EnsureDirectory(path);
                // 1. 序列化对象为二进制
                byte[] bytes = SerializationUtility.SerializeValue(data, DataFormat.Binary);
                // 2. AES加密
                bytes = AESEncrypt(bytes, DataSettingsRuntimeLoader.Current.Password);
                // 3. 写入文件
                File.WriteAllBytes(path, bytes);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"保存加密数据失败: {path} → {ex.Message}");
            }
        }

        #endregion

        #region 数据加载

        /// <summary>
        /// 从文件加载对象（基于数据管线加密配置自动判断是否加密）
        /// </summary>
        public static T Load<T>(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (ext == ".json")
                return LoadJson<T>(path);

            if (DataSettingsRuntimeLoader.Current.EnableEncryption)
                return LoadEncrypted<T>(path);

            return LoadPlain<T>(path);
        }

        /// <summary>
        /// 从内存字节加载对象。
        /// 用于 Android / iOS 的 StreamingAssets URI，避免将 jar:file:// URI 交给 System.IO。
        /// </summary>
        public static T LoadFromBytes<T>(byte[] bytes, string extension)
        {
            try
            {
                if (bytes == null || bytes.Length == 0)
                    return default;

                string ext = extension ?? string.Empty;
                if (!ext.StartsWith("."))
                    ext = "." + ext;
                ext = ext.ToLowerInvariant();

                if (ext == ".json")
                {
                    // 兼容旧版本导出的 UTF-8 BOM JSON。
                    string json = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                    return JsonConvert.DeserializeObject<T>(json, GetJsonSettings());
                }

                if (DataSettingsRuntimeLoader.Current.EnableEncryption)
                    bytes = AESDecrypt(bytes, DataSettingsRuntimeLoader.Current.Password);

                return SerializationUtility.DeserializeValue<T>(bytes, DataFormat.Binary);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"从字节加载数据失败（扩展名：{extension}）：{ex.Message}");
                return default;
            }
        }

        /// <summary>
        /// 不加密 明文从文件加载对象
        /// </summary>
        public static T LoadPlain<T>(string path)
        {
            try
            {
                if (!File.Exists(path)) return default;
                byte[] bytes = File.ReadAllBytes(path);
                return SerializationUtility.DeserializeValue<T>(bytes, DataFormat.Binary);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"加载明文失败: {path} → {ex.Message}");
                return default;
            }
        }

        /// <summary>
        /// AES 解密从文件加载对象
        /// </summary>
        public static T LoadEncrypted<T>(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    LogUtil.Warn("DataUtil", $"文件不存在: {path}");
                    return default;
                }
                // 1. 读取文件
                byte[] bytes = File.ReadAllBytes(path);
                // 2. AES解密
                bytes = AESDecrypt(bytes, DataSettingsRuntimeLoader.Current.Password);
                // 3. 反序列化为对象
                return SerializationUtility.DeserializeValue<T>(bytes, DataFormat.Binary);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"加载加密数据失败: {path} → {ex.Message}");
                return default;
            }
        }

        #endregion

        #region Json相关

        public static void SaveJson<T>(string path, T data)
        {
            try
            {
                var settings = GetJsonSettings();
                string json = JsonConvert.SerializeObject(data, settings);

                PathUtil.EnsureDirectory(path);
                File.WriteAllText(path, json);

                LogUtil.Success("DataUtil", $"JSON 保存成功：{path}");
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"保存 JSON 失败: {path} → {ex.Message}");
            }
        }

        public static T LoadJson<T>(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    LogUtil.Warn("DataUtil", $"JSON 文件不存在：{path}");
                    return default;
                }

                string json = File.ReadAllText(path);
                var settings = GetJsonSettings();

                return JsonConvert.DeserializeObject<T>(json, settings);
            }
            catch (Exception ex)
            {
                LogUtil.Error("DataUtil", $"加载 JSON 失败: {path} → {ex.Message}");
                return default;
            }
        }

        internal static JsonSerializerSettings GetJsonSettings()
        {
            return CachedJsonSettings;
        }

        private static JsonSerializerSettings CreateJsonSettings()
        {
            var settings = new JsonSerializerSettings
            {
                Formatting = Formatting.Indented,
                ReferenceLoopHandling = ReferenceLoopHandling.Ignore
            };

            // 注册所有 Unity 类型转换器（与导出及存档配置共用同一来源）
            foreach (Newtonsoft.Json.JsonConverter converter in CreateUnityConverters())
                settings.Converters.Add(converter);

            return settings;
        }

        private static IEnumerable<Newtonsoft.Json.JsonConverter> CreateUnityConverters()
        {
            return new Newtonsoft.Json.JsonConverter[]
            {
                new Vector2Converter(),
                new Vector3Converter(),
                new Vector4Converter(),
                new QuaternionConverter(),
                new ColorConverter(),
                new DecimalConverter(),
                new Matrix4x4Converter(),
                new BoundsConverter(),
                new RectConverter(),
                new RectOffsetConverter()
            };
        }

        #endregion

        #region AES加密解密

        private static byte[] Compress(byte[] data)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(
                       output,
                       System.IO.Compression.CompressionLevel.Fastest,
                       true))
                gzip.Write(data, 0, data.Length);
            return output.ToArray();
        }

        private static byte[] Decompress(byte[] data)
        {
            using var input = new MemoryStream(data, false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            return output.ToArray();
        }

        // ------------------------------------------------------------
        // AES v2 信封格式：FENC(4) | Version=2(1) | Salt(16) | IV(16) | Ciphertext(N) | HMAC-SHA256(32)
        // 读取时若不匹配 v2 头则回退旧版 v1 解密，保证历史文件可读。
        // ------------------------------------------------------------
        private static readonly byte[] AesV2Magic = { (byte)'F', (byte)'E', (byte)'N', (byte)'C', 0x02 };
        private const int AesSaltSize = 16;
        private const int AesIvSize = 16;
        private const int AesKeySize = 32;
        private const int AesMacSize = 32;
        private const int AesV2Iterations = 10000;
        private const int AesLegacyIterations = 1000;
        private static readonly byte[] LegacySalt = Encoding.UTF8.GetBytes("Fink_AES_Salt");
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (byte[] EncKey, byte[] MacKey)> DerivedKeyCache = new();

        private static (byte[] EncKey, byte[] MacKey) DeriveKeysV2(string password, byte[] salt)
        {
            string cacheKey = $"{password}\u001f{Convert.ToBase64String(salt)}";
            return DerivedKeyCache.GetOrAdd(cacheKey, _ =>
            {
                using var kdf = new Rfc2898DeriveBytes(password, salt, AesV2Iterations, HashAlgorithmName.SHA256);
                return (kdf.GetBytes(AesKeySize), kdf.GetBytes(AesKeySize));
            });
        }

        private static bool StartsWithMagic(byte[] data, byte[] magic)
        {
            if (data == null || data.Length < magic.Length)
                return false;
            for (int i = 0; i < magic.Length; i++)
            {
                if (data[i] != magic[i])
                    return false;
            }
            return true;
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right, int rightOffset, int length)
        {
            if (left == null || right == null || left.Length != length || right.Length - rightOffset < length)
                return false;

            int diff = 0;
            for (int i = 0; i < length; i++)
                diff |= left[i] ^ right[rightOffset + i];
            return diff == 0;
        }

        /// <summary>
        /// AES-256-CBC + HMAC-SHA256（Encrypt-then-MAC，随机 Salt + 随机 IV）。
        /// </summary>
        private static byte[] AESEncrypt(byte[] data, string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("AES 加密密码不能为空。");

            byte[] salt = new byte[AesSaltSize];
            byte[] iv = new byte[AesIvSize];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
                rng.GetBytes(iv);
            }

            var (encKey, macKey) = DeriveKeysV2(password, salt);
            byte[] ciphertext;
            using (Aes aes = Aes.Create())
            {
                aes.Key = encKey;
                aes.IV = iv;
                aes.Padding = PaddingMode.PKCS7;
                using var ms = new MemoryStream();
                using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                    cs.Write(data, 0, data.Length);
                ciphertext = ms.ToArray();
            }

            int payloadLen = AesV2Magic.Length + AesSaltSize + AesIvSize + ciphertext.Length;
            byte[] envelope = new byte[payloadLen + AesMacSize];
            int offset = 0;
            Buffer.BlockCopy(AesV2Magic, 0, envelope, offset, AesV2Magic.Length);
            offset += AesV2Magic.Length;
            Buffer.BlockCopy(salt, 0, envelope, offset, AesSaltSize);
            offset += AesSaltSize;
            Buffer.BlockCopy(iv, 0, envelope, offset, AesIvSize);
            offset += AesIvSize;
            Buffer.BlockCopy(ciphertext, 0, envelope, offset, ciphertext.Length);

            using (var hmac = new HMACSHA256(macKey))
            {
                byte[] tag = hmac.ComputeHash(envelope, 0, payloadLen);
                Buffer.BlockCopy(tag, 0, envelope, payloadLen, AesMacSize);
            }

            return envelope;
        }

        /// <summary>
        /// AES 解密：优先校验 v2 信封（HMAC 验证通过后解密），否则回退旧版 v1 解密。
        /// </summary>
        private static byte[] AESDecrypt(byte[] data, string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException("AES 解密密码不能为空。");

            if (StartsWithMagic(data, AesV2Magic))
            {
                int headerLen = AesV2Magic.Length + AesSaltSize + AesIvSize;
                if (data.Length < headerLen + AesMacSize)
                    throw new CryptographicException("加密数据头或校验码不完整。");

                int macOffset = data.Length - AesMacSize;
                byte[] salt = new byte[AesSaltSize];
                byte[] iv = new byte[AesIvSize];
                Buffer.BlockCopy(data, AesV2Magic.Length, salt, 0, AesSaltSize);
                Buffer.BlockCopy(data, AesV2Magic.Length + AesSaltSize, iv, 0, AesIvSize);

                var (encKey, macKey) = DeriveKeysV2(password, salt);
                using (var hmac = new HMACSHA256(macKey))
                {
                    byte[] expectedTag = hmac.ComputeHash(data, 0, macOffset);
                    if (!FixedTimeEquals(expectedTag, data, macOffset, AesMacSize))
                        throw new CryptographicException("加密数据完整性校验失败（密钥错误或数据已被篡改）。");
                }

                int cipherLen = macOffset - headerLen;
                using Aes aes = Aes.Create();
                aes.Key = encKey;
                aes.IV = iv;
                aes.Padding = PaddingMode.PKCS7;
                using var ms = new MemoryStream();
                using (var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                    cs.Write(data, headerLen, cipherLen);
                return ms.ToArray();
            }

            // 兼容旧版 v1 固定盐/确定性 IV 数据（只读兼容）。
            using (Aes aes = Aes.Create())
            using (var key = new Rfc2898DeriveBytes(password, LegacySalt, AesLegacyIterations, HashAlgorithmName.SHA256))
            {
                aes.Key = key.GetBytes(AesKeySize);
                aes.IV = key.GetBytes(AesIvSize);
                aes.Padding = PaddingMode.PKCS7;

                using var ms = new MemoryStream();
                using (var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                    cs.Write(data, 0, data.Length);
                return ms.ToArray();
            }
        }

        private static string GetSaveEncryptionPassword()
        {
            if (!SaveSettingsRuntimeLoader.TryGet(out var settings) || settings == null)
                throw new InvalidOperationException("SaveSettingsAsset 未配置，无法取得存档加密配置。");

            if (string.IsNullOrEmpty(settings.Password))
                throw new InvalidOperationException("存档加密密码不能为空。");

            return settings.Password;
        }

        private static void ValidateSaveFormat(EnvironmentState.DataLoadMode format)
        {
            if (format != EnvironmentState.DataLoadMode.Json &&
                format != EnvironmentState.DataLoadMode.Binary)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(format),
                    format,
                    "存档格式只支持 Json 或 Binary。");
            }
        }

        #endregion

        #region 类型映射与查找
        /// <summary>
        /// 类型映射字符串名
        /// </summary>
        private static readonly Dictionary<string, Type> PrimitiveTypes = new()
        {
            { "int", typeof(int) },
            { "float", typeof(float) },
            { "double", typeof(double) },
            { "long", typeof(long) },
            { "bool", typeof(bool) },
            { "string", typeof(string) },

            { "short", typeof(short) },
            { "ushort", typeof(ushort) },
            { "byte", typeof(byte) },
            { "sbyte", typeof(sbyte) },
            { "uint", typeof(uint) },
            { "ulong", typeof(ulong) },

            { "decimal", typeof(decimal) },
            { "char", typeof(char) },

            { "DateTime", typeof(DateTime) },

            { "Vector2", typeof(Vector2) },
            { "Vector3", typeof(Vector3) },
            { "Vector4", typeof(Vector4) },
            { "Color", typeof(Color) },
            { "Matrix4x4", typeof(Matrix4x4) },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearTypeCacheOnDomainReset() => FindTypeCache.Clear();

        /// <summary>
        /// 根据类型名全局查找类型（兼容不同命名空间）
        /// </summary>
        public static Type FindType(string typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return null;

            if (FindTypeCache.TryGetValue(typeName, out Type cached))
                return cached;

            Type resolved = FindTypeUncached(typeName);
            if (resolved != null)
                FindTypeCache.TryAdd(typeName, resolved);
            return resolved;
        }

        private static Type FindTypeUncached(string typeName)
        {

            // === 支持数组类型 T[] ===
            if (typeName.EndsWith("[]"))
            {
                string elemTypeName = typeName[..^2];
                Type elemType = FindType(elemTypeName);  // 递归查找元素类型
                return elemType?.MakeArrayType();     // 构造真正的数组类型 T[]
            }

            // === 自动支持泛型 ===
            if (typeName.Contains("<") && typeName.Contains(">"))
                return FindGenericType(typeName);

            // === 基础类型映射 ===
            if (PrimitiveTypes.TryGetValue(typeName, out var t))
                return t;

            // === 常见泛型定义映射 ===
            switch (typeName)
            {
                case "List":
                    return typeof(List<>);
                case "Dictionary":
                    return typeof(Dictionary<,>);
                case "HashSet":
                    return typeof(HashSet<>);
            }

            // === 尝试从反射中查找 ===
            Type type = Type.GetType(typeName);
            if (type != null) return type;

            // === 优先查找框架自动生成的数据类（避免与 UnityEditor 内部类冲突） ===
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = asm.GetTypes().FirstOrDefault(x =>
                            x.Name == typeName &&
                            x.Namespace != null &&
                            x.Namespace.Contains("Data.AutoGen.DataClass")  // 优先你的数据类
                    );

                    if (type != null)
                        return type;
                }
                catch
                {
                    // ignored
                }
            }

            // === 再退而求其次查找所有同名类型（但排除 UnityEditor.* 命名空间） ===
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    type = asm.GetTypes().FirstOrDefault(x =>
                        x.Name == typeName &&
                        (x.Namespace == null || !x.Namespace.StartsWith("UnityEditor"))
                    );

                    if (type != null)
                        return type;
                }
                catch
                {
                    // ignored
                }
            }
            return null;
        }

        /// <summary>
        /// 支持递归解析的泛型类型查找（如 Dictionary<string, List<GameItemData>>）
        /// </summary>
        public static Type FindGenericType(string fullName)
        {
            try
            {
                int start = fullName.IndexOf('<');
                int end = fullName.LastIndexOf('>');
                string mainTypeName = fullName[..start].Trim();
                string inner = fullName[(start + 1)..end].Trim();

                string[] args = SplitGenericArgs(inner);
                var argTypes = args.Select(FindType).ToArray();

                var mainType = FindType(mainTypeName);

                return mainType is { IsGenericTypeDefinition: true } ? mainType.MakeGenericType(argTypes) : null;
            }
            catch (Exception ex)
            {
                // 特殊处理：忽略“Value cannot be null”这种低级错误
                if (ex.Message.Contains("Value cannot be null"))
                    return null;
                // 其他类型解析问题仍然提示
                LogUtil.Warn("DataUtil", $"泛型类型解析失败: {fullName} ({ex.Message})");
                return null;
            }
        }

        /// <summary>
        /// 拆分泛型参数字符串，自动忽略嵌套尖括号
        /// </summary>
        public static string[] SplitGenericArgs(string inner)
        {
            List<string> parts = new();
            int depth = 0;
            int start = 0;

            for (int i = 0; i < inner.Length; i++)
            {
                char c = inner[i];
                if (c == '<') depth++;
                else if (c == '>') depth--;
                else if (c == ',' && depth == 0)
                {
                    parts.Add(inner[start..i].Trim());
                    start = i + 1;
                }
            }

            parts.Add(inner[start..].Trim());
            return parts.ToArray();
        }

        #endregion
    }
}
