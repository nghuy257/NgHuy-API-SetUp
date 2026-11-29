using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace NgHuyAPI
{
    /// <summary>Live status of a key as reported by /api/usage/token, /v1/dashboard/billing, or /api/public/check-key.</summary>
    internal sealed class KeyStatus
    {
        internal string Status { get; set; }
        internal bool Active { get; set; }
        internal string Product { get; set; }
        internal long UsedQuota { get; set; }
        internal long RemainQuota { get; set; }
        internal long TotalQuota { get; set; }
        internal bool UnlimitedQuota { get; set; }
        internal long ExpiredTime { get; set; }
        internal string DisplaySummary { get; set; }

        internal string ShortSummary
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(DisplaySummary))
                {
                    return DisplaySummary;
                }

                List<string> parts = new List<string>();
                parts.Add(PackageLabel(Product, TotalQuota, UnlimitedQuota));
                if (!UnlimitedQuota)
                {
                    parts.Add("left " + QuotaLabel(RemainQuota));
                }
                string expiry = ExpiryLabel(ExpiredTime);
                if (!string.IsNullOrEmpty(expiry))
                {
                    parts.Add("until " + expiry);
                }
                if (!Active)
                {
                    parts.Add(string.IsNullOrEmpty(Status) ? "inactive" : Status);
                }
                return string.Join(" | ", parts.ToArray());
            }
        }

        internal static string PackageLabel(string product, long quota, bool unlimited)
        {
            string name = string.IsNullOrWhiteSpace(product) ? "key" : product.ToUpperInvariant();
            return name + " " + (unlimited ? "UNLIMITED" : QuotaLabel(quota));
        }

        internal static string QuotaLabel(long quota)
        {
            if (quota <= 0)
            {
                return "0";
            }
            if (quota >= 1000000000L)
            {
                return Trim(quota / 1000000000d) + "B";
            }
            if (quota >= 1000000L)
            {
                return Trim(quota / 1000000d) + "M";
            }
            if (quota >= 1000L)
            {
                return Trim(quota / 1000d) + "K";
            }
            return quota.ToString(CultureInfo.InvariantCulture);
        }

        internal static string ExpiryLabel(long unixSeconds)
        {
            if (unixSeconds <= 0)
            {
                return string.Empty;
            }
            DateTime local = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSeconds).ToLocalTime();
            return local.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
        }

        private static string Trim(double value)
        {
            string text = value.ToString("0.#", CultureInfo.InvariantCulture);
            return text;
        }
    }

    /// <summary>Talks to the gateway key status / quota endpoints.</summary>
    internal static class KeyStatusClient
    {
        /// <summary>
        /// Extracts an sk- API key from a nghuyapi:// link
        /// (nghuyapi://sk-..., nghuyapi://open/sk-...).
        /// </summary>
        internal static string FromProtocolLink(string link)
        {
            if (string.IsNullOrWhiteSpace(link))
            {
                return null;
            }
            string value = link.Trim();
            if (!value.StartsWith("nghuyapi:", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            value = value.Substring("nghuyapi:".Length).Trim('/', '\\', ' ');
            int query = value.IndexOf('?');
            if (query >= 0)
            {
                value = value.Substring(0, query);
            }
            value = Uri.UnescapeDataString(value);
            string[] parts = value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return null;
            }
            string last = parts[parts.Length - 1].Trim();
            if (last.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                return last;
            }
            return null;
        }

        internal static async Task<KeyStatus> CheckAsync(string key)
        {
            string trimmed = (key ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return null;
            }

            using (HttpClient client = CreateClient(trimmed))
            {
                KeyStatus usage = await TryGetTokenUsageAsync(client).ConfigureAwait(false);
                if (usage != null)
                {
                    return usage;
                }

                KeyStatus billing = await TryGetBillingAsync(client).ConfigureAwait(false);
                if (billing != null)
                {
                    return billing;
                }

                return await TryPublicCheckKeyAsync(client, trimmed).ConfigureAwait(false);
            }
        }

        internal static KeyStatus ParseTokenUsage(string json)
        {
            return ParseTokenUsage(json, UtcNowUnixSeconds());
        }

        internal static KeyStatus ParseTokenUsage(string json, long nowUnixSeconds)
        {
            Dictionary<string, object> root = Json.DeserializeDictionary(json);
            bool ok = Bool(root, "code") || Bool(root, "success");
            Dictionary<string, object> data = Json.AsDictionary(Get(root, "data"));
            if (data == null || (!ok && !string.Equals(Str(data, "object"), "token_usage", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            long totalUsed = Long(data, "total_used");
            long totalAvailable = Long(data, "total_available");
            long totalGranted = Long(data, "total_granted");
            if (totalGranted <= 0 && (totalAvailable > 0 || totalUsed > 0))
            {
                totalGranted = totalUsed + totalAvailable;
            }
            bool unlimited = Bool(data, "unlimited_quota");
            long expiresAt = Long(data, "expires_at");
            bool expired = expiresAt > 0 && expiresAt <= nowUnixSeconds;
            bool exhausted = !unlimited && totalAvailable <= 0 && totalGranted > 0;
            bool active = !expired && !exhausted;
            string name = Str(data, "name").Trim();
            if (name.Length > 18)
            {
                name = name.Substring(0, 18);
            }

            return new KeyStatus
            {
                Status = expired ? "expired" : exhausted ? "exhausted" : "active",
                Active = active,
                Product = string.IsNullOrWhiteSpace(name) ? "key" : name,
                UsedQuota = totalUsed,
                RemainQuota = totalAvailable,
                TotalQuota = totalGranted,
                UnlimitedQuota = unlimited,
                ExpiredTime = expiresAt
            };
        }

        internal static KeyStatus ParseBilling(string subscriptionJson, string usageJson, long nowUnixSeconds)
        {
            Dictionary<string, object> sub = Json.DeserializeDictionary(subscriptionJson);
            double limitUsd = Double(sub, "hard_limit_usd");
            if (limitUsd <= 0)
            {
                limitUsd = Double(sub, "system_hard_limit_usd");
            }
            long accessUntil = Long(sub, "access_until");
            bool unlimited = limitUsd >= 100000000d;
            if (!unlimited && limitUsd <= 0 && accessUntil <= 0)
            {
                return null;
            }

            double usedUsd = 0;
            if (!string.IsNullOrWhiteSpace(usageJson))
            {
                try
                {
                    Dictionary<string, object> usage = Json.DeserializeDictionary(usageJson);
                    usedUsd = Double(usage, "total_usage") / 100d;
                }
                catch
                {
                }
            }

            double remainUsd = Math.Max(0d, limitUsd - usedUsd);
            bool expired = accessUntil > 0 && accessUntil <= nowUnixSeconds;
            bool exhausted = !unlimited && limitUsd > 0 && remainUsd <= 0d;
            bool active = !expired && !exhausted;

            List<string> parts = new List<string>();
            parts.Add(unlimited ? "KEY UNLIMITED" : "KEY $" + limitUsd.ToString("0.##", CultureInfo.InvariantCulture));
            if (!unlimited)
            {
                parts.Add("left $" + remainUsd.ToString("0.##", CultureInfo.InvariantCulture));
            }
            string expiry = KeyStatus.ExpiryLabel(accessUntil);
            if (!string.IsNullOrEmpty(expiry))
            {
                parts.Add("until " + expiry);
            }
            if (!active)
            {
                parts.Add(expired ? "expired" : "exhausted");
            }

            return new KeyStatus
            {
                Status = expired ? "expired" : exhausted ? "exhausted" : "active",
                Active = active,
                Product = "key",
                UnlimitedQuota = unlimited,
                ExpiredTime = accessUntil,
                DisplaySummary = string.Join(" | ", parts.ToArray())
            };
        }

        private static async Task<KeyStatus> TryGetTokenUsageAsync(HttpClient client)
        {
            try
            {
                using (HttpResponseMessage response = await client.GetAsync(AppPaths.ClaudeCodeBaseUrl + "/api/usage/token").ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParseTokenUsage(body);
                }
            }
            catch
            {
                return null;
            }
        }

        private static async Task<KeyStatus> TryGetBillingAsync(HttpClient client)
        {
            try
            {
                using (HttpResponseMessage subResponse = await client.GetAsync(AppPaths.BaseUrl + "/dashboard/billing/subscription").ConfigureAwait(false))
                {
                    if (!subResponse.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string subBody = await subResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
                    string usageBody = null;
                    try
                    {
                        using (HttpResponseMessage usageResponse = await client.GetAsync(AppPaths.BaseUrl + "/dashboard/billing/usage").ConfigureAwait(false))
                        {
                            if (usageResponse.IsSuccessStatusCode)
                            {
                                usageBody = await usageResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
                            }
                        }
                    }
                    catch
                    {
                    }
                    return ParseBilling(subBody, usageBody, UtcNowUnixSeconds());
                }
            }
            catch
            {
                return null;
            }
        }

        private static async Task<KeyStatus> TryPublicCheckKeyAsync(HttpClient client, string key)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["key"] = key;
            ApiEnvelope response = await PostAsync(client, AppPaths.ClaudeCodeBaseUrl + "/api/public/check-key", payload).ConfigureAwait(false);
            if (!response.Success)
            {
                return null;
            }

            Dictionary<string, object> data = response.Data ?? new Dictionary<string, object>();
            return new KeyStatus
            {
                Status = Str(data, "status"),
                Active = Bool(data, "active"),
                Product = Str(data, "product"),
                UsedQuota = Long(data, "used_quota"),
                RemainQuota = Long(data, "remain_quota"),
                TotalQuota = Long(data, "total_quota"),
                UnlimitedQuota = Bool(data, "unlimited_quota"),
                ExpiredTime = Long(data, "expired_time")
            };
        }

        private static HttpClient CreateClient(string key)
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            client.DefaultRequestHeaders.Add("User-Agent", "NgHuyAPI/1.2");
            return client;
        }

        private static long UtcNowUnixSeconds()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        private static async Task<ApiEnvelope> PostAsync(HttpClient client, string url, Dictionary<string, object> payload)
        {
            ApiEnvelope envelope = new ApiEnvelope();
            try
            {
                using (StringContent content = new StringContent(Json.Serialize(payload), Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = await client.PostAsync(url, content).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        envelope.Message = "Gateway returned HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return envelope;
                    }

                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    Dictionary<string, object> root;
                    try
                    {
                        root = Json.DeserializeDictionary(body);
                    }
                    catch
                    {
                        envelope.Message = "Gateway returned HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                        return envelope;
                    }

                    envelope.Success = Bool(root, "success");
                    envelope.Message = Str(root, "message");
                    envelope.Data = Json.AsDictionary(Get(root, "data"));
                    if (!envelope.Success && string.IsNullOrWhiteSpace(envelope.Message))
                    {
                        envelope.Message = "Gateway returned HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
                    }
                    return envelope;
                }
            }
            catch (Exception ex)
            {
                envelope.Success = false;
                envelope.Message = ex.Message;
                return envelope;
            }
        }

        private static object Get(Dictionary<string, object> values, string name)
        {
            object value;
            return values != null && values.TryGetValue(name, out value) ? value : null;
        }

        private static string Str(Dictionary<string, object> values, string name)
        {
            object value = Get(values, name);
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static bool Bool(Dictionary<string, object> values, string name)
        {
            object value = Get(values, name);
            if (value is bool)
            {
                return (bool)value;
            }
            bool parsed;
            return value != null && bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) && parsed;
        }

        private static double Double(Dictionary<string, object> values, string name)
        {
            object value = Get(values, name);
            if (value == null)
            {
                return 0d;
            }
            double parsed;
            return double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed)
                ? parsed
                : 0d;
        }

        private static long Long(Dictionary<string, object> values, string name)
        {
            object value = Get(values, name);
            if (value == null)
            {
                return 0;
            }
            long parsed;
            if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            double asDouble;
            if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out asDouble))
            {
                return (long)asDouble;
            }
            return 0;
        }

        private sealed class ApiEnvelope
        {
            internal bool Success { get; set; }
            internal string Message { get; set; }
            internal Dictionary<string, object> Data { get; set; }
        }
    }

    /// <summary>Registers the nghuyapi:// link handler for the current user (no admin rights needed).</summary>
    internal static class ProtocolRegistrar
    {
        internal const string Scheme = "nghuyapi";

        internal static void Register(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return;
            }

            string command = "\"" + exePath + "\" \"%1\"";
            using (RegistryKey root = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Scheme))
            {
                if (root == null)
                {
                    return;
                }
                root.SetValue(string.Empty, "URL:NgHuy API", RegistryValueKind.String);
                root.SetValue("URL Protocol", string.Empty, RegistryValueKind.String);
                using (RegistryKey icon = root.CreateSubKey("DefaultIcon"))
                {
                    if (icon != null)
                    {
                        icon.SetValue(string.Empty, "\"" + exePath + "\",0", RegistryValueKind.String);
                    }
                }
                using (RegistryKey open = root.CreateSubKey(@"shell\open\command"))
                {
                    if (open != null)
                    {
                        string existing = Convert.ToString(open.GetValue(string.Empty, string.Empty));
                        if (!string.Equals(existing, command, StringComparison.OrdinalIgnoreCase))
                        {
                            open.SetValue(string.Empty, command, RegistryValueKind.String);
                        }
                    }
                }
            }
        }

        internal static bool IsRegistered(string exePath)
        {
            try
            {
                using (RegistryKey open = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + Scheme + @"\shell\open\command"))
                {
                    if (open == null)
                    {
                        return false;
                    }
                    string existing = Convert.ToString(open.GetValue(string.Empty, string.Empty));
                    return existing.IndexOf(exePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
