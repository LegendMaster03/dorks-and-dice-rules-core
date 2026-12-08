using Microsoft.Extensions.Hosting;
using System.Net;
using RulesCore.Content;

namespace RulesCore.Host;

public static class RulesCoreApplication
{
    public static WebApplication Create(
        string[] args,
        Action<WebApplicationBuilder>? configureBuilder = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configureBuilder?.Invoke(builder);
        var settings = RulesCoreSettings.Read(builder.Configuration);

        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole();
        builder.Services.Configure<HostOptions>(options =>
            options.ShutdownTimeout = TimeSpan.FromSeconds(15));
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(new NativeCatalogStore(settings.Ruleset.RulesetId));
        builder.Services.AddSingleton(services => new NativeCatalogRegistry(
            settings.Ruleset.RulesetId,
            services.GetRequiredService<NativeCatalogStore>(),
            settings.AdditionalRulesets.Select(location => location.RulesetId)));
        builder.Services.AddSingleton(new NativePublicDistributionPolicy(builder.Configuration));
        builder.Services.AddSingleton(new NativeReferenceAccessPolicy(builder.Configuration));
        builder.Services.AddSingleton<INativeCatalogReadiness>(services =>
            services.GetRequiredService<NativeCatalogStore>());
        builder.Services.AddHostedService<NativeCatalogInitializer>();

        // Character Sheet uses ordinary Site delegation on the public ingress.
        // Private-only Wiki references retain their separate private tunnel.
        var baseUrl = builder.Configuration["ToolHost:BaseUrl"];
        if (settings.Surface is ApiSurfaceMode.PrivateOnly or ApiSurfaceMode.PublicOnly)
        {
            // No credential bypass: missing Site address yields HTTP 503.
            if (!string.IsNullOrEmpty(baseUrl) &&
                (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var parsed) ||
                 (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)))
                throw new ArgumentException("ToolHost:BaseUrl must be an HTTP(S) URL.");
            if (settings.Surface == ApiSurfaceMode.PrivateOnly)
            {
                builder.Services.AddHttpClient<PrivateReferenceTicketValidator>(client =>
                {
                    if (!string.IsNullOrWhiteSpace(baseUrl)) client.BaseAddress = new Uri(baseUrl);
                    client.Timeout = TimeSpan.FromSeconds(3);
                }).ConfigurePrimaryHttpMessageHandler(() =>
                    new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
            }
            builder.Services.AddHttpClient<CharacterSheetMechanicsTicketValidator>(client =>
            {
                if (!string.IsNullOrWhiteSpace(baseUrl)) client.BaseAddress = new Uri(baseUrl);
                client.Timeout = TimeSpan.FromSeconds(3);
            }).ConfigurePrimaryHttpMessageHandler(() =>
                new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        }

        // Native-only initial creation may be attested by the character-owning
        // application. No configured key means the existing route remains closed.
        // This provider never accepts manifested parents or character-specific
        // feat eligibility; those require their own independent authority.
        var originCreationKey = builder.Configuration["OriginCreationAuthority:SharedKey"];
        if (!string.IsNullOrWhiteSpace(originCreationKey))
            builder.Services.AddSingleton<INativeOriginHostBiologicalAuthorityProvider>(
                new SignedNativeOnlyBiologicalAuthorityProvider(
                    Convert.FromBase64String(originCreationKey), TimeProvider.System));

        // A separately provisioned server-only evidence key enables the narrow
        // Life Experiences plan provider. Delegation remains mandatory; it
        // alone does not authenticate persisted source/choice state.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["CharacterAuthority:LifeExperiencesSigningKey"]))
        {
            var authorityKey = SignedLifeExperienceAuthorityProvider.DecodeKey(
                builder.Configuration["CharacterAuthority:LifeExperiencesSigningKey"]!);
            builder.Services.AddSingleton<INativeLifeExperienceHostAuthorityProvider>(services =>
                new SignedLifeExperienceAuthorityProvider(
                    services.GetRequiredService<NativeCatalogStore>(), authorityKey, TimeProvider.System));
        }

        // Rest evidence uses a distinct owner-service key and purpose. The
        // existing Life Experiences key is not accepted for health transitions.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["CharacterAuthority:RestSigningKey"]))
        {
            var restKey = SignedRestAuthorityProvider.DecodeKey(
                builder.Configuration["CharacterAuthority:RestSigningKey"]!);
            builder.Services.AddSingleton<INativeRestHostAuthorityProvider>(services =>
                new SignedRestAuthorityProvider(services.GetRequiredService<NativeCatalogStore>(),
                    restKey, TimeProvider.System));
        }

        // Magic authority is separately provisioned from rest, Origin and life
        // experience authority. No generic or permissive authority is registered.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["CharacterAuthority:MagicSigningKey"]))
        {
            var magicKey = SignedNativeMagicAuthority.DecodeKey(
                builder.Configuration["CharacterAuthority:MagicSigningKey"]!);
            builder.Services.AddSingleton(new SignedNativeMagicAuthority(magicKey, TimeProvider.System));
            // Same authenticated owning character service, distinct HMAC
            // purpose and payload. Magic evidence cannot authorize a class plan.
            builder.Services.AddSingleton(new SignedNativeClassDecisionAuthority(magicKey, TimeProvider.System));
            builder.Services.AddSingleton(new SignedOrdinaryArmorTrainingAuthority(magicKey, TimeProvider.System));
        }

        // Integration tests may replace HTTP transport after host service registration.
        configureServices?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapGet("/health", () => Results.Ok(new { status = "alive" }));
        app.MapGet("/ready", (INativeCatalogReadiness catalog) =>
        {
            var state = catalog.Current();
            return state.IsReady
                ? Results.Ok(new { status = "ready" })
                : Results.Json(new { status = "not_ready", reason = state.Reason }, statusCode: 503);
        });

        // Deployment can require every configured package without revealing
        // individual unpublished package IDs or failure details on public ingress.
        app.MapGet("/ready/all", (NativeCatalogRegistry registry) =>
            registry.RulesetIds.All(id => registry.GetStore(id).Current().IsReady)
                ? Results.Ok(new { status = "ready" })
                : Results.Json(new { status = "not_ready" }, statusCode: 503));
        // Detailed operational readiness is local to the actual host connection.
        // Do not use X-Forwarded-For, request Host, or an unverified header as identity.
        app.MapGet("/ready/rulesets/{rulesetId}", (HttpContext context, string rulesetId,
            NativeCatalogRegistry registry) =>
        {
            if (context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address))
                return Results.NotFound();
            if (!registry.TryGetStore(rulesetId, out var store)) return Results.NotFound();
            var snapshot = store!.Snapshot;
            return snapshot is not null
                ? Results.Ok(new { rulesetId, status = "ready", fingerprint = snapshot.Fingerprint })
                : Results.Json(new { rulesetId, status = "not_ready" }, statusCode: 503);
        });

        if (settings.Surface == ApiSurfaceMode.PrivateOnly)
        {
            app.MapNativePrivateReferences();
            app.MapAuthenticatedNativeMechanics(privateTunnel: true);
            app.MapRulesetResolution(privateTunnel: true);
        }
        else
        {
            app.MapNativePublicReferences();
            app.MapNativeAuthenticatedReferences();
            app.MapAuthenticatedNativeMechanics(privateTunnel: false);
            app.MapRulesetResolution(privateTunnel: false);
        }
        // Unrecognized API paths never resolve to the UI or a legacy endpoint.
        app.Map("/api/{**unmatched}", () => Results.NotFound(new { error = "api_not_found" }));

        app.Lifetime.ApplicationStarted.Register(() =>
            app.Logger.LogInformation(
                "Rules Core started with surface {ApiSurface}, ruleset {RulesetId}",
                settings.Surface, settings.Ruleset.RulesetId));
        app.Lifetime.ApplicationStopping.Register(() =>
            app.Logger.LogInformation("Rules Core stopping"));
        return app;
    }
}
