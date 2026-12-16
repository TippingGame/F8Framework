using System;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;

namespace F8Framework.Core
{
    public static partial class Util
    {
        public static class Converter
        {
            /// <summary>
            /// 解码base64；
            /// </summary>
            /// <param name="context">需要解码的内容</param>
            /// <returns>解码后的内容</returns>
            public static string DecodeFromBase64(string context)
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(context));
            }

            /// <summary>
            /// 编码base64；
            /// </summary>
            /// <param name="context">需要编码的内容</param>
            /// <returns>编码后的内容</returns>
            public static string EncodeToBase64(string context)
            {
                return Convert.ToBase64String(Encoding.UTF8.GetBytes(context));
            }

            public static string ConvertToHexString(string srcData)
            {
                return ConvertToHexString(Encoding.UTF8.GetBytes(srcData));
            }

            public static string ConvertToHexString(byte[] bytes)
            {
                if (bytes == null || bytes.Length == 0) return string.Empty;
                const string digits = "0123456789abcdef";
                var chars = new char[bytes.Length * 2];
                for (int i = 0; i < bytes.Length; i++)
                {
                    chars[2 * i] = digits[bytes[i] >> 4];
                    chars[2 * i + 1] = digits[bytes[i] & 15];
                }
                return new string(chars);
            }

            /// <summary>
            /// 约束数值长度，少增多减；
            /// 例如128约束5位等于12800，1024约束3位等于102；
            /// </summary>
            /// <param name="srcValue">原始数值</param>
            /// <param name="length">需要保留的长度</param>
            /// <returns>修改后的int数值</returns>
            public static long RetainInt64(long srcValue, ushort length)
            {
                if (length == 0)
                    return 0;
                var len = srcValue.ToString().Length;
                if (len > length)
                {
                    string sub = srcValue.ToString().Substring(0, length);
                    return long.Parse(sub);
                }
                else
                {
                    var result = srcValue * (long)Math.Pow(10, length - len);
                    return result;
                }
            }

            public static int RetainInt32(int srcValue, ushort length)
            {
                if (length == 0)
                    return 0;
                var len = srcValue.ToString().Length;
                if (len > length)
                {
                    string sub = srcValue.ToString().Substring(0, length);
                    return int.Parse(sub);
                }
                else
                {
                    var result = srcValue * (int)Math.Pow(10, length - len);
                    return result;
                }
            }

            /// <summary>
            /// 转换byte长度到对应单位；
            /// </summary>
            /// <param name="bytes">byte长度</param>
            /// <param name="decimals">保留的小数长度</param>
            /// <returns>格式化后的单位</returns>
            public static string FormatBytes(long bytes, int decimals = 2)
            {
                string[] suffix = { "Byte", "KB", "MB", "GB", "TB" };
                int i = 0;
                double dblSByte = bytes;
                if (bytes > 1024)
                    for (i = 0; (bytes / 1024) > 0; i++, bytes /= 1024)
                        dblSByte = bytes / 1024.0;
                return $"{Math.Round(dblSByte, decimals)}{suffix[i]}";
            }

            /// <summary>
            /// object类型转换为bytes
            /// </summary>
            /// <param name="obj">对象</param>
            /// <returns>byte数组</returns>
            public static byte[] Object2Bytes(object obj)
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    var formatter = new BinaryFormatter();
                    formatter.Serialize(ms, obj);
                    return ms.GetBuffer();
                }
            }

            public static string Convert2String(byte[] bytes)
            {
                return Encoding.UTF8.GetString(bytes);
            }
        }
    }
}