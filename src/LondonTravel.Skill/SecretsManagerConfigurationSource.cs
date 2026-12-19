// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using Amazon.SecretsManager;
using Microsoft.Extensions.Configuration;

namespace MartinCostello.LondonTravel.Skill;

internal sealed class SecretsManagerConfigurationSource(IAmazonSecretsManager client) : IConfigurationSource, IDisposable
{
    private readonly IAmazonSecretsManager _client = client;
    private bool _disposed;

    public IConfigurationProvider Build(IConfigurationBuilder builder)
        => new SecretsManagerConfigurationProvider(_client);

    public void Dispose()
    {
        if (!_disposed)
        {
            _client.Dispose();
            _disposed = true;
        }
    }
}
