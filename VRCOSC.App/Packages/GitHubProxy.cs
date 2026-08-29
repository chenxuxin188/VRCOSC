// Copyright (c) VolcanicArts. Licensed under the GPL-3.0 License.
// See the LICENSE file in the repository root for full license text.

using Octokit;

namespace VRCOSC.App.Packages;

public static class GitHubProxy
{
    private const string client_id = "70c1b7af05288131463c";
    private const string client_secret = "";

    public static GitHubClient Client = new(new ProductHeaderValue("VRCOSC"))
    {
        // the client secret isn't checked into source, so fall back to unauthenticated access
        // rather than throwing out of the type initialiser and taking package loading with it
        Credentials = string.IsNullOrEmpty(client_secret)
            ? Credentials.Anonymous
            : new Credentials(client_id, client_secret, AuthenticationType.Basic)
    };
}