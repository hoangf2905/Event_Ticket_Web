using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using EventGO.Application.Auditing;
using EventGO.Application.Authentication;
using EventGO.Infrastructure.Auditing;
using EventGO.Infrastructure.Authentication;
using EventGO.Infrastructure.Identity;
using EventGO.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using EventGO.Application.Organizations;
using EventGO.Infrastructure.Organizations;
using EventGO.Application.Organizers;
using EventGO.Infrastructure.Organizers;
using EventGO.Application.Orders;
using EventGO.Application.Payments;
using EventGO.Application.Reservations;
using EventGO.Infrastructure.Orders;
using EventGO.Infrastructure.Payments;
using EventGO.Infrastructure.Reservations;
using EventGO.Application.Authorization;
using EventGO.Application.Chat;
using EventGO.Application.Events;
using EventGO.Application.Statistics;
using EventGO.Application.Storage;
using EventGO.Application.Tickets;
using EventGO.Infrastructure.Authorization;
using EventGO.Infrastructure.Chat;
using EventGO.Infrastructure.Email;
using EventGO.Infrastructure.Events;
using EventGO.Infrastructure.Statistics;
using EventGO.Infrastructure.Storage;
using EventGO.Infrastructure.Tickets;
using Minio;

namespace EventGO.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình ConnectionStrings:DefaultConnection.");
        }

        services.AddDbContext<EventGoDbContext>(options =>
        {
            options.UseSqlServer(connectionString);
        });

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan =
                    TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<EventGoDbContext>()
            .AddDefaultTokenProviders()
            .AddSignInManager();

        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromHours(1);
        });

        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Issuer),
                "Jwt:Issuer không được để trống.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Audience),
                "Jwt:Audience không được để trống.")
            .Validate(
                options => options.HasValidSecretKey(),
                "Jwt:SecretKey phải là Base64 của ít nhất 32 byte.")
            .Validate(
                options => options.AccessTokenMinutes is > 0 and <= 60,
                "Jwt:AccessTokenMinutes phải từ 1 đến 60.")
            .Validate(options => options.RefreshTokenDays is > 0 and <= 30,
                "Jwt:RefreshTokenDays phải từ 1 đến 30.")
            .ValidateOnStart();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services
            .AddOptions<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;

                options.MapInboundClaims = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,

                        RequireSignedTokens = true,
                        RequireExpirationTime = true,

                        ValidIssuer = jwt.Issuer,
                        ValidAudience = jwt.Audience,

                        IssuerSigningKey = new SymmetricSecurityKey(
                            Convert.FromBase64String(jwt.SecretKey)),

                        ValidAlgorithms =
                            new[] { SecurityAlgorithms.HmacSha256 },

                        NameClaimType = JwtRegisteredClaimNames.Sub,
                        RoleClaimType = ClaimTypes.Role,
                        ClockSkew = TimeSpan.FromSeconds(30)
                    };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var subject = context.Principal?
                            .FindFirstValue(JwtRegisteredClaimNames.Sub);

                        var stamp = context.Principal?
                            .FindFirstValue("security_stamp");

                        if (!Guid.TryParse(subject, out var userId)
                            || string.IsNullOrWhiteSpace(stamp))
                        {
                            context.Fail("Token không hợp lệ.");
                            return;
                        }

                        var userManager = context.HttpContext
                            .RequestServices
                            .GetRequiredService<
                                UserManager<ApplicationUser>>();

                        var user = await userManager.FindByIdAsync(
                            userId.ToString());

                        if (user is null
                            || !user.IsActive
                            || user.SecurityStamp != stamp
                            || await userManager.IsLockedOutAsync(user))
                        {
                            context.Fail(
                                "Tài khoản hoặc phiên đăng nhập không hợp lệ.");
                            return;
                        }

                        // UC01 luồng 6C: cờ đọc từ database, không từ JWT, nên
                        // token cấp lại bằng refresh token vẫn bị chặn đến khi đổi mật khẩu.
                        if (user.MustChangePassword
                            && context.Principal?.Identity is ClaimsIdentity identity)
                        {
                            identity.AddClaim(new Claim(
                                AuthClaimTypes.PasswordChangeRequired,
                                "true"));
                        }
                    }
                };
            });

        services.AddScoped<JwtTokenService>();
        services.AddScoped<RefreshTokenService>();
        services.AddScoped<IRefreshTokenService>(provider => provider.GetRequiredService<RefreshTokenService>());
        services.AddScoped<EventGO.Application.TicketTypes.ITicketTypeService, EventGO.Infrastructure.TicketTypes.TicketTypeService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<
            IAccountAdministrationService,
            AccountAdministrationService>();
        services.AddScoped<
            IPasswordResetEmailSender,
            SmtpPasswordResetEmailSender>();
        services.AddOptions<PasswordResetEmailOptions>()
            .Bind(configuration.GetSection(
                PasswordResetEmailOptions.SectionName))
            .Validate<IHostEnvironment>(
                (options, environment) => PasswordResetEmailOptions.IsAllowedResetUrl(
                    options.ResetUrl,
                    environment.IsDevelopment()),
                "PasswordResetEmail:ResetUrl phải là URL HTTPS (http chỉ dùng khi Development).")
            .ValidateOnStart();
        services.AddOptions<PasswordResetOptions>()
            .Bind(configuration.GetSection(PasswordResetOptions.SectionName));
        services.AddScoped<PasswordResetService>();
        services.AddSingleton<ChannelPasswordResetRequestQueue>();
        services.AddSingleton<IPasswordResetRequestQueue>(provider =>
            provider.GetRequiredService<ChannelPasswordResetRequestQueue>());
        services.AddHostedService<PasswordResetRequestWorker>();
        services.AddOptions<EmailConfirmationOptions>()
            .Bind(configuration.GetSection(EmailConfirmationOptions.SectionName))
            .Validate<IHostEnvironment>(
                (options, environment) => PasswordResetEmailOptions.IsAllowedResetUrl(
                    options.ConfirmUrl,
                    environment.IsDevelopment()),
                "EmailConfirmation:ConfirmUrl phải là URL HTTPS (http chỉ dùng khi Development).")
            .ValidateOnStart();
        services.AddScoped<IEmailConfirmationSender, SmtpEmailConfirmationSender>();
        services.AddScoped<EmailConfirmationService>();
        services.AddSingleton<ChannelEmailConfirmationRequestQueue>();
        services.AddSingleton<IEmailConfirmationRequestQueue>(provider =>
            provider.GetRequiredService<ChannelEmailConfirmationRequestQueue>());
        services.AddHostedService<EmailConfirmationRequestWorker>();
        services.AddOptions<ExternalLoginOptions>()
            .Bind(configuration.GetSection(ExternalLoginOptions.SectionName))
            .Validate<IHostEnvironment>(
                (options, environment) => PasswordResetEmailOptions.IsAllowedResetUrl(
                    options.RedirectBaseUrl,
                    environment.IsDevelopment()),
                "ExternalLogin:RedirectBaseUrl phải là URL HTTPS (http chỉ dùng khi Development).")
            .Validate(
                options => options.HasValidGraphApiVersion(),
                "ExternalLogin:Facebook:GraphApiVersion phải có dạng v23.0.")
            .ValidateOnStart();
        // ExternalIdentityClient là typed HttpClient, đăng ký ở Program.cs.
        services.AddScoped<IExternalLoginService, ExternalLoginService>();
        services.AddHttpContextAccessor();
        services.AddScoped<IAdminAuditLogger, AdminAuditLogger>();
        services.AddScoped<IAdminAuditLogQueryService, AdminAuditLogQueryService>();
        services.AddScoped<IAdminOrderQueryService, AdminOrderQueryService>();
        services.AddScoped<IDashboardStatisticsService, DashboardStatisticsService>();
        services.AddScoped<IOrganizationAuthorizer, OrganizationAuthorizer>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IOrganizerApplicationService, OrganizerApplicationService>();
        services.AddScoped<IOrganizerApplicationNotifier, SmtpOrganizerApplicationNotifier>();
        services.AddScoped<IEventStaffService, EventStaffService>();
        services.AddScoped<IEventStaffNotifier, SmtpEventStaffNotifier>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IEventQueryService, EventQueryService>();
        services.AddScoped<ISavedEventService, SavedEventService>();
        services.AddScoped<IEventCategoryService, EventCategoryService>();
        services.AddScoped<IEventReviewService, EventReviewService>();
        services.AddScoped<IEventApprovalNotifier, SmtpEventApprovalNotifier>();
        services.AddScoped<IEventChangeNotifier, SmtpEventChangeNotifier>();
        services.AddOptions<EventApprovalOptions>()
            .Bind(configuration.GetSection(EventApprovalOptions.SectionName));
        services.AddOptions<GeminiOptions>()
            .Bind(configuration.GetSection(GeminiOptions.SectionName));
        services
            .AddOptions<TicketQrOptions>()
            .Bind(configuration.GetSection(TicketQrOptions.SectionName))
            .Validate(
                options => options.HasValidSigningKey(),
                "TicketQr:SigningKey phải là Base64 của ít nhất 32 byte.")
            .ValidateOnStart();
        services.AddSingleton<TicketQrTokens>();
        services.AddOptions<CheckInOptions>()
            .Bind(configuration.GetSection(CheckInOptions.SectionName))
            .Validate(
                options => options.OpensBeforeStart >= TimeSpan.Zero,
                "CheckIn:OpensBeforeStart không được âm.")
            .ValidateOnStart();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<IReservationExpirationService, ReservationService>();
        services.AddScoped<
            IReservationDatabaseOperations,
            SqlServerReservationDatabaseOperations>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentCompletionService, PaymentCompletionService>();
        services.AddScoped<ITicketEmailSender, SmtpTicketEmailSender>();
        services.AddMemoryCache();
        services
            .AddOptions<PaymentGateOptions>()
            .Bind(configuration.GetSection(PaymentGateOptions.SectionName));
        services.AddSingleton<IPaymentGatewayClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<PaymentGateOptions>>();
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            var timeoutSeconds = opts.Value.TimeoutSeconds > 0
                ? opts.Value.TimeoutSeconds
                : 10;
            var httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };
            return new HttpPaymentGatewayClient(httpClient, opts);
        });
        services.AddScoped<IPaymentService, PaymentService>();
        services
            .AddOptions<SePayOptions>()
            .Bind(configuration.GetSection(SePayOptions.SectionName));
        services.AddScoped<ISePayWebhookService, SePayWebhookService>();
        services.AddSingleton(TimeProvider.System);

        services
            .AddOptions<MinioOptions>()
            .Bind(configuration.GetSection(MinioOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Endpoint),
                "Minio:Endpoint không được để trống.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.AccessKey),
                "Minio:AccessKey không được để trống.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.SecretKey),
                "Minio:SecretKey không được để trống.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.BucketName),
                "Minio:BucketName không được để trống.");

        services.AddSingleton<IMinioClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<MinioOptions>>().Value;
            return new MinioClient()
                .WithEndpoint(opts.NormalizedEndpoint)
                .WithCredentials(opts.AccessKey, opts.SecretKey)
                .WithSSL(opts.EffectiveUseSsl)
                .Build();
        });
        services.AddSingleton<IObjectStorageService, MinioObjectStorageService>();
        services.AddScoped<IFileStorageService, FileStorageService>();

        services.AddOptions<ReservationOptions>()
            .Bind(configuration.GetSection(ReservationOptions.SectionName));
        services.AddHostedService<ReservationExpirationWorker>();
        services.AddOptions<EmailOutboxOptions>()
            .Bind(configuration.GetSection(EmailOutboxOptions.SectionName));
        services.AddScoped<EmailOutbox>();
        services.AddScoped<EmailOutboxProcessor>();
        services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
        services.AddHostedService<EmailOutboxWorker>();
        services.AddHostedService<PlatformAdminBootstrapper>();

        return services;
    }
}
