using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using BatchExporter.AccTracker.Models;

namespace BatchExporter.AccTracker.Services
{
    /// <summary>
    /// Service for interacting with Autodesk Construction Cloud (ACC) APIs
    /// Uses APS (Autodesk Platform Services) authentication
    /// </summary>
    public class AccApiService : IDisposable
    {
        private readonly TrackerConfig _config;
        private readonly HttpClient _httpClient;

        // APS/ACC API endpoints
        private const string AuthBaseUrl = "https://developer.api.autodesk.com/authentication/v2";
        private const string AccBaseUrl = "https://developer.api.autodesk.com/construction/issues/v1";
        private const string DataMgmtBaseUrl = "https://developer.api.autodesk.com/data/v1";

        public AccApiService(TrackerConfig config)
        {
            _config = config;
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        #region Authentication

        /// <summary>
        /// Get OAuth2 token using client credentials (2-legged OAuth)
        /// For user context operations, use 3-legged OAuth
        /// </summary>
        public async Task<bool> AuthenticateAsync()
        {
            if (string.IsNullOrEmpty(_config.Acc.ClientId) || string.IsNullOrEmpty(_config.Acc.ClientSecret))
            {
                return false;
            }

            // Check if existing token is still valid
            if (!string.IsNullOrEmpty(_config.Acc.AccessToken) && _config.Acc.TokenExpiry > DateTime.UtcNow.AddMinutes(5))
            {
                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _config.Acc.AccessToken);
                return true;
            }

            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, $"{AuthBaseUrl}/token");

                // Basic auth header with client credentials
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_config.Acc.ClientId}:{_config.Acc.ClientSecret}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

                var content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("grant_type", "client_credentials"),
                    new KeyValuePair<string, string>("scope", "data:read data:write account:read")
                });
                request.Content = content;

                var response = await _httpClient.SendAsync(request);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return false;
                }

                var tokenResponse = JObject.Parse(json);
                _config.Acc.AccessToken = tokenResponse["access_token"]?.ToString();
                var expiresIn = tokenResponse["expires_in"]?.Value<int>() ?? 3600;
                _config.Acc.TokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn);

                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _config.Acc.AccessToken);

                // Save config with new token
                _config.Save();

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Start 3-legged OAuth flow (returns URL to open in browser)
        /// </summary>
        public string GetAuthorizationUrl(string callbackUrl)
        {
            var scopes = "data:read data:write account:read";
            return $"{AuthBaseUrl}/authorize?response_type=code&client_id={_config.Acc.ClientId}&redirect_uri={Uri.EscapeDataString(callbackUrl)}&scope={Uri.EscapeDataString(scopes)}";
        }

        /// <summary>
        /// Complete 3-legged OAuth with authorization code
        /// </summary>
        public async Task<bool> ExchangeCodeForTokenAsync(string code, string callbackUrl)
        {
            try
            {
                var request = new HttpRequestMessage(HttpMethod.Post, $"{AuthBaseUrl}/token");

                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_config.Acc.ClientId}:{_config.Acc.ClientSecret}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

                var content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("grant_type", "authorization_code"),
                    new KeyValuePair<string, string>("code", code),
                    new KeyValuePair<string, string>("redirect_uri", callbackUrl)
                });
                request.Content = content;

                var response = await _httpClient.SendAsync(request);
                var json = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode) return false;

                var tokenResponse = JObject.Parse(json);
                _config.Acc.AccessToken = tokenResponse["access_token"]?.ToString();
                var expiresIn = tokenResponse["expires_in"]?.Value<int>() ?? 3600;
                _config.Acc.TokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn);

                _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _config.Acc.AccessToken);
                _config.Save();

                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region Issues API

        /// <summary>
        /// Create an issue in ACC from tracker data
        /// </summary>
        public async Task<string> CreateIssueAsync(TrackerRow row, string title, string description)
        {
            if (!await EnsureAuthenticatedAsync()) return null;

            var projectId = _config.Acc.ProjectId;
            var url = $"{AccBaseUrl}/projects/{projectId}/issues";

            var issue = new
            {
                title = title,
                description = description,
                status = "open",
                issueTypeId = _config.Acc.IssueTypeId,
                issueSubtypeId = string.IsNullOrEmpty(_config.Acc.IssueSubtypeId) ? null : _config.Acc.IssueSubtypeId,
                customAttributes = new[]
                {
                    new { attributeDefinitionId = "revitElementId", value = row.ElementId.ToString() },
                    new { attributeDefinitionId = "revitUniqueId", value = row.UniqueId },
                    new { attributeDefinitionId = "category", value = row.Category }
                }
            };

            var json = JsonConvert.SerializeObject(issue, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                var response = await _httpClient.PostAsync(url, content);
                var responseJson = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JObject.Parse(responseJson);
                    return result["id"]?.ToString();
                }
            }
            catch
            {
                // Log error
            }

            return null;
        }

        /// <summary>
        /// Update an existing issue
        /// </summary>
        public async Task<bool> UpdateIssueAsync(string issueId, string title, string description, string status = null)
        {
            if (!await EnsureAuthenticatedAsync()) return false;

            var projectId = _config.Acc.ProjectId;
            var url = $"{AccBaseUrl}/projects/{projectId}/issues/{issueId}";

            var issue = new Dictionary<string, object>
            {
                { "title", title },
                { "description", description }
            };

            if (!string.IsNullOrEmpty(status))
            {
                issue["status"] = status;
            }

            var json = JsonConvert.SerializeObject(issue);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            try
            {
                var request = new HttpRequestMessage(new HttpMethod("PATCH"), url);
                request.Content = content;

                var response = await _httpClient.SendAsync(request);
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Get issue types for the project
        /// </summary>
        public async Task<List<AccIssueType>> GetIssueTypesAsync()
        {
            if (!await EnsureAuthenticatedAsync()) return new List<AccIssueType>();

            var projectId = _config.Acc.ProjectId;
            var url = $"{AccBaseUrl}/projects/{projectId}/issue-types";

            try
            {
                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JObject.Parse(json);
                    var types = new List<AccIssueType>();

                    foreach (var type in result["results"] ?? new JArray())
                    {
                        types.Add(new AccIssueType
                        {
                            Id = type["id"]?.ToString(),
                            Title = type["title"]?.ToString()
                        });
                    }

                    return types;
                }
            }
            catch
            {
                // Log error
            }

            return new List<AccIssueType>();
        }

        #endregion

        #region Projects & Hubs

        /// <summary>
        /// Get list of ACC hubs (accounts) the user has access to
        /// </summary>
        public async Task<List<AccHub>> GetHubsAsync()
        {
            if (!await EnsureAuthenticatedAsync()) return new List<AccHub>();

            var url = $"{DataMgmtBaseUrl}/hubs";

            try
            {
                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JObject.Parse(json);
                    var hubs = new List<AccHub>();

                    foreach (var hub in result["data"] ?? new JArray())
                    {
                        // Filter for BIM 360 / ACC hubs
                        var hubType = hub["attributes"]?["extension"]?["type"]?.ToString();
                        if (hubType == "hubs:autodesk.bim360:Account" || hubType == "hubs:autodesk.core:Hub")
                        {
                            hubs.Add(new AccHub
                            {
                                Id = hub["id"]?.ToString(),
                                Name = hub["attributes"]?["name"]?.ToString()
                            });
                        }
                    }

                    return hubs;
                }
            }
            catch
            {
                // Log error
            }

            return new List<AccHub>();
        }

        /// <summary>
        /// Get list of projects in a hub
        /// </summary>
        public async Task<List<AccProject>> GetProjectsAsync(string hubId)
        {
            if (!await EnsureAuthenticatedAsync()) return new List<AccProject>();

            var url = $"{DataMgmtBaseUrl}/hubs/{hubId}/projects";

            try
            {
                var response = await _httpClient.GetAsync(url);
                var json = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var result = JObject.Parse(json);
                    var projects = new List<AccProject>();

                    foreach (var project in result["data"] ?? new JArray())
                    {
                        projects.Add(new AccProject
                        {
                            Id = project["id"]?.ToString(),
                            Name = project["attributes"]?["name"]?.ToString()
                        });
                    }

                    return projects;
                }
            }
            catch
            {
                // Log error
            }

            return new List<AccProject>();
        }

        #endregion

        #region Bulk Operations

        /// <summary>
        /// Sync multiple tracker rows to ACC as issues
        /// </summary>
        public async Task<SyncSummary> SyncToAccAsync(List<TrackerRow> rows)
        {
            var summary = new SyncSummary();

            if (!_config.Acc.CreateIssues)
            {
                return summary;
            }

            if (!await EnsureAuthenticatedAsync())
            {
                summary.Errors.Add("Failed to authenticate with ACC");
                return summary;
            }

            foreach (var row in rows)
            {
                // Build issue title and description from tracked parameters
                var title = BuildIssueTitle(row);
                var description = BuildIssueDescription(row);

                if (string.IsNullOrEmpty(row.AccIssueId))
                {
                    // Create new issue
                    var issueId = await CreateIssueAsync(row, title, description);
                    if (!string.IsNullOrEmpty(issueId))
                    {
                        row.AccIssueId = issueId;
                        row.AccSyncStatus = SyncStatus.Synced;
                        summary.IssuesCreatedInAcc++;
                    }
                    else
                    {
                        row.AccSyncStatus = SyncStatus.Error;
                        summary.Errors.Add($"Failed to create issue for element {row.ElementId}");
                    }
                }
                else
                {
                    // Update existing issue
                    var success = await UpdateIssueAsync(row.AccIssueId, title, description);
                    if (success)
                    {
                        row.AccSyncStatus = SyncStatus.Synced;
                        summary.IssuesUpdatedInAcc++;
                    }
                    else
                    {
                        row.AccSyncStatus = SyncStatus.Error;
                        summary.Errors.Add($"Failed to update issue {row.AccIssueId}");
                    }
                }
            }

            return summary;
        }

        private string BuildIssueTitle(TrackerRow row)
        {
            // Use Mark or first identifier parameter
            foreach (var param in _config.TrackedParameters)
            {
                if (param.IsIdentifier && row.Values.TryGetValue(param.Name, out var val))
                {
                    return $"{row.Category}: {val}";
                }
            }
            return $"{row.Category}: Element {row.ElementId}";
        }

        private string BuildIssueDescription(TrackerRow row)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"**Revit Element ID:** {row.ElementId}");
            sb.AppendLine($"**Category:** {row.Category}");
            sb.AppendLine();

            foreach (var param in _config.TrackedParameters)
            {
                if (param.SyncToAcc && row.Values.TryGetValue(param.Name, out var val))
                {
                    sb.AppendLine($"**{param.ExcelColumn}:** {val}");
                }
            }

            return sb.ToString();
        }

        #endregion

        private async Task<bool> EnsureAuthenticatedAsync()
        {
            if (string.IsNullOrEmpty(_config.Acc.AccessToken) || _config.Acc.TokenExpiry <= DateTime.UtcNow)
            {
                return await AuthenticateAsync();
            }

            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _config.Acc.AccessToken);
            return true;
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }

    // Helper models for ACC API responses
    public class AccHub
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    public class AccProject
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    public class AccIssueType
    {
        public string Id { get; set; }
        public string Title { get; set; }
    }
}
