// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Net.Http.Json;

namespace MartinCostello.LondonTravel.Skill.Clients;

/// <summary>
/// Defines the client for the skill's API.
/// </summary>
/// <param name="httpClient">The <see cref="HttpClient"/> to use.</param>
internal sealed class SkillClient(HttpClient httpClient)
{
    /// <summary>
    /// Get the current user's preferences from the skill's API as an asynchronous operation.
    /// </summary>
    /// <param name="authorization">The authorization to use for the API.</param>
    /// <param name="cancellationToken">The optional cancellation token to use.</param>
    /// <returns>
    /// A <see cref="Task{TResult}"/> representing the asynchronous operation to get the current user's preferences from the skill API.
    /// </returns>
    public async Task<SkillUserPreferences> GetPreferencesAsync(
        string authorization,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/preferences");
        request.Headers.Authorization = new("Bearer", authorization);

        // Buffer the response so that reading the body is subject to the HttpClient's timeout
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync(AppJsonSerializerContext.Default.SkillUserPreferences, cancellationToken) ?? new();
    }
}
