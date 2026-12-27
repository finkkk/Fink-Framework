using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace FinkFramework.Runtime.Localization
{
    /// <summary>
    /// 本地化文本格式化工具，支持位置参数和基础命名参数。
    /// </summary>
    public static class LocalizationFormatter
    {
        private static readonly Regex placeholderBodyPattern = new Regex(
            @"^(?<name>[A-Za-z_][A-Za-z0-9_.-]*)(?<format>:[^{}]+)?$",
            RegexOptions.Compiled);
        private static readonly Regex positionalBodyPattern = new Regex(
            @"^(?<index>[0-9]+)(?<format>:[^{}]+)?$",
            RegexOptions.Compiled);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, PropertyInfo[]> AnonymousPropertyCache = new();
        private static string cachedCultureLocale;
        private static CultureInfo cachedCulture;

        /// <summary>
        /// 使用位置参数、单个命名值或单个匿名对象格式化文本。
        /// </summary>
        public static bool TryFormat(
            string template,
            object[] arguments,
            out string value,
            out string error)
        {
            value = template ?? string.Empty;
            error = null;

            if (arguments == null || arguments.Length == 0 || string.IsNullOrEmpty(template))
                return true;

            if (arguments.Length == 1 && IsAnonymousObject(arguments[0]))
            {
                try
                {
                    var namedValues = ReadObjectValues(arguments[0]);
                    return TryFormatNamed(template, namedValues, out value, out error);
                }
                catch (Exception exception)
                {
                    value = template;
                    error = $"读取命名参数失败：{exception.Message}";
                    return false;
                }
            }

            bool handled = false;
            if (arguments.Length == 1
                && TryFormatSingleNamedValue(
                    template,
                    arguments[0],
                    out value,
                    out error,
                    out handled))
            {
                return true;
            }

            if (handled)
                return false;

            try
            {
                value = string.Format(ResolveFormatCulture(), template, arguments);
                return true;
            }
            catch (FormatException exception)
            {
                error = $"位置参数格式错误：{exception.Message}";
                return false;
            }
        }

        /// <summary>
        /// 处理“一个直接传入值对应一个命名占位符（可重复出现）”的便捷格式化形式。
        /// </summary>
        private static bool TryFormatSingleNamedValue(
            string template,
            object argument,
            out string value,
            out string error,
            out bool handled)
        {
            value = template ?? string.Empty;
            error = null;
            handled = false;

            if (string.IsNullOrEmpty(template))
                return false;

            string singleName = null;
            bool hasPositional = false;
            int distinctCount = 0;

            for (int i = 0; i < template.Length; i++)
            {
                char ch = template[i];
                if (ch == '{')
                {
                    if (i + 1 < template.Length && template[i + 1] == '{')
                    {
                        i++;
                        continue;
                    }

                    int closeIndex = template.IndexOf('}', i + 1);
                    if (closeIndex < 0)
                        break;

                    string body = template.Substring(i + 1, closeIndex - i - 1);
                    i = closeIndex;

                    if (positionalBodyPattern.IsMatch(body))
                    {
                        hasPositional = true;
                        continue;
                    }

                    Match match = placeholderBodyPattern.Match(body);
                    if (!match.Success)
                        continue;

                    string name = match.Groups["name"].Value;
                    if (singleName == null)
                    {
                        singleName = name;
                        distinctCount = 1;
                    }
                    else if (!string.Equals(singleName, name, StringComparison.Ordinal))
                    {
                        distinctCount++;
                    }
                }
                else if (ch == '}' && i + 1 < template.Length && template[i + 1] == '}')
                {
                    i++;
                }
            }

            if (distinctCount == 0)
                return false;

            // 混用位置占位符和命名占位符时，不能猜测单个值应该绑定到谁。
            if (hasPositional)
            {
                handled = true;
                error = "直接传值不能混用位置占位符和命名占位符，请使用 Tuple 或匿名对象。";
                return false;
            }

            handled = true;
            if (distinctCount != 1)
            {
                error =
                    $"直接传值只支持恰好一个命名占位符，当前检测到 {distinctCount} 个不同名称；" +
                    "多个命名占位符请使用 Tuple 或匿名对象。";
                return false;
            }

            return TryFormatNamedCore(template, singleName, argument, null, out value, out error);
        }

        /// <summary>
        /// 使用显式命名参数格式化文本。
        /// </summary>
        public static bool TryFormat(
            string template,
            (string Name, object Value)[] arguments,
            out string value,
            out string error)
        {
            var namedValues = new Dictionary<string, object>(StringComparer.Ordinal);
            if (arguments != null)
            {
                for (int i = 0; i < arguments.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(arguments[i].Name))
                    {
                        value = template ?? string.Empty;
                        error = "命名参数名称不能为空。";
                        return false;
                    }

                    if (!namedValues.TryAdd(arguments[i].Name, arguments[i].Value))
                    {
                        value = template ?? string.Empty;
                        error = $"命名参数重复：{arguments[i].Name}";
                        return false;
                    }
                }
            }

            return TryFormatNamed(template, namedValues, out value, out error);
        }

        /// <summary>
        /// 使用命名参数替换模板中的命名占位符，并保留缺失参数原文。
        /// </summary>
        private static bool TryFormatNamed(
            string template,
            IReadOnlyDictionary<string, object> values,
            out string value,
            out string error)
        {
            return TryFormatNamedCore(template, null, null, values, out value, out error);
        }

        private static bool TryFormatNamedCore(
            string template,
            string singleName,
            object singleValue,
            IReadOnlyDictionary<string, object> values,
            out string value,
            out string error)
        {
            value = template ?? string.Empty;
            error = null;

            if (string.IsNullOrEmpty(template))
                return true;

            bool success = true;
            string formatError = null;
            try
            {
                var sb = new System.Text.StringBuilder(template.Length);
                for (int i = 0; i < template.Length; i++)
                {
                    char ch = template[i];
                    if (ch == '{')
                    {
                        if (i + 1 < template.Length && template[i + 1] == '{')
                        {
                            sb.Append('{');
                            i++;
                            continue;
                        }

                        int closeIndex = template.IndexOf('}', i + 1);
                        if (closeIndex < 0)
                        {
                            sb.Append(template, i, template.Length - i);
                            break;
                        }

                        string body = template.Substring(i + 1, closeIndex - i - 1);
                        Match match = placeholderBodyPattern.Match(body);
                        if (!match.Success)
                        {
                            sb.Append(template, i, closeIndex - i + 1);
                            i = closeIndex;
                            continue;
                        }

                        string name = match.Groups["name"].Value;
                        object argument;
                        bool found;
                        if (values != null)
                        {
                            found = values.TryGetValue(name, out argument);
                        }
                        else
                        {
                            found = string.Equals(singleName, name, StringComparison.Ordinal);
                            argument = found ? singleValue : null;
                        }

                        if (!found)
                        {
                            success = false;
                            formatError = $"缺少命名参数：{name}";
                            sb.Append(template, i, closeIndex - i + 1);
                        }
                        else
                        {
                            string format = match.Groups["format"].Success
                                ? match.Groups["format"].Value.Substring(1)
                                : null;
                            sb.Append(FormatValue(argument, format));
                        }

                        i = closeIndex;
                        continue;
                    }

                    if (ch == '}' && i + 1 < template.Length && template[i + 1] == '}')
                    {
                        sb.Append('}');
                        i++;
                        continue;
                    }

                    sb.Append(ch);
                }

                value = sb.ToString();
            }
            catch (Exception exception)
            {
                value = template;
                error = $"命名参数格式化失败：{exception.Message}";
                return false;
            }

            error = formatError;
            return success;
        }

        /// <summary>
        /// 解析当前本地化语言对应的 CultureInfo（带缓存），失败时回退到系统当前区域性。
        /// </summary>
        private static CultureInfo ResolveFormatCulture()
        {
            string locale = LocalizationManager.CurrentLocale;
            if (string.IsNullOrWhiteSpace(locale))
                return CultureInfo.CurrentCulture;

            if (string.Equals(cachedCultureLocale, locale, StringComparison.OrdinalIgnoreCase) && cachedCulture != null)
                return cachedCulture;

            CultureInfo resolved = CultureInfo.CurrentCulture;
            try
            {
                resolved = CultureInfo.GetCultureInfo(locale.Replace('_', '-'));
            }
            catch (CultureNotFoundException)
            {
                // 无法映射到 .NET 区域性时回退系统区域性。
            }

            cachedCultureLocale = locale;
            cachedCulture = resolved;
            return resolved;
        }

        /// <summary>
        /// 使用当前游戏语言区域性将单个参数转换为文本。
        /// </summary>
        private static string FormatValue(object value, string format)
        {
            if (value == null)
                return string.Empty;

            if (value is IFormattable formattable)
                return formattable.ToString(format, ResolveFormatCulture());

            return value.ToString();
        }

        /// <summary>
        /// 读取匿名对象的公共可读非索引属性，作为命名占位符的参数字典。
        /// 仅在调用方明确传入匿名对象时使用，避免反射普通业务对象。
        /// </summary>
        private static Dictionary<string, object> ReadObjectValues(object source)
        {
            Type type = source.GetType();
            PropertyInfo[] properties = AnonymousPropertyCache.GetOrAdd(type, t =>
            {
                var list = new List<PropertyInfo>();
                foreach (PropertyInfo property in t.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (property.CanRead && property.GetIndexParameters().Length == 0)
                        list.Add(property);
                }
                return list.ToArray();
            });

            var values = new Dictionary<string, object>(properties.Length, StringComparer.Ordinal);
            for (int i = 0; i < properties.Length; i++)
                values[properties[i].Name] = properties[i].GetValue(source, null);

            return values;
        }

        /// <summary>
        /// 判断参数是否为编译器生成的匿名对象。
        /// </summary>
        private static bool IsAnonymousObject(object value)
        {
            if (value == null)
                return false;

            Type type = value.GetType();
            return Attribute.IsDefined(type, typeof(CompilerGeneratedAttribute), false)
                && type.Name.IndexOf("AnonymousType", StringComparison.Ordinal) >= 0;
        }
    }
}
