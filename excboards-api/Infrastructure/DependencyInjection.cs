using Application.Sitemap;
using Application.Auth;
using Application.Boards;
using Application.Bookmarks;
using Application.Follows;
using Application.Likes;
using Application.Interfaces;
using Application.Storage;
using Application.Tags;
using Application.Admin;
using Application.WorldBoards;
using BusinessLayer.DTO;
using Domain.Interfaces;
using Infrastructure.Identity;
using Infrastructure.Identity.Interfaces;
using Infrastructure.Identity.Repositories;
using Infrastructure.Identity.Services;
using Infrastructure.Persistence;
using Infrastructure.Persistence.Repositories;
using Infrastructure.Presence;
using Infrastructure.Security;
using Infrastructure.Storage;
using Infrastructure.Storage.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebSockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder) =>
        builder.AddPersistence().AddStorage().AddIdentityAndAuth().AddBoardServices().AddRedis();

    public static IHostApplicationBuilder AddBackgroundWorkers(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<FileCleanupOptions>(
            builder.Configuration.GetSection("FileCleanupOptions"));
        builder.Services.Configure<BoardDeletionOptions>(
            builder.Configuration.GetSection("BoardDeletionOptions"));
        builder.Services.Configure<RefreshTokenCleanupOptions>(
            builder.Configuration.GetSection("RefreshTokenCleanupOptions"));

        builder.Services.AddScoped<OrphanedUserBoardFileCleanupJob>();
        builder.Services.AddScoped<OrphanedWorldBoardFileCleanupJob>();
        builder.Services.AddScoped<RefreshTokenCleanupJob>();
        builder.Services.AddScoped<DeletedBoardsCleanupJob>();
        
        return builder;
    }

    public static IHostApplicationBuilder AddRedis(this IHostApplicationBuilder builder)
    {
        var redisConnectionString = builder.Configuration["Redis"];

        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            var redisConfig = ConfigurationOptions.Parse(redisConnectionString);
            redisConfig.ChannelPrefix = RedisChannel.Literal("excboards:");
            
            var mux = ConnectionMultiplexer.Connect(redisConfig);
            builder.Services.AddSingleton<IConnectionMultiplexer>(mux);
            builder.Services.AddStackExchangeRedisCache(options =>
                {
                    options.ConnectionMultiplexerFactory = 
                        () => Task.FromResult<IConnectionMultiplexer>(mux);
                    options.InstanceName = "excboards:";
                }
            );
            builder.Services.AddSingleton<IPresenceStore, RedisPresenceStore>();
        }
        else
        {
            builder.Services.AddSingleton<IPresenceStore, InMemoryPresenceStore>();
        }
        
        return builder;
    }
    
    public static IHostApplicationBuilder AddIdentityAndAuth(this IHostApplicationBuilder builder)
    {
        builder.Services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();
        builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("JwtOptions"));
        builder.Services.AddScoped<ITokenService, TokenService>();

        builder.Services.AddScoped<IUserService, UserService>();
        builder.Services.AddScoped<IAuthService, AuthService>();
        
        builder.Services.AddScoped<IUserRepository, UserRepository>();
        builder.Services.AddScoped<IUserAccessService, CachedUserAccessService>();
        builder.Services.AddScoped<IAdminUserStore, AdminUserStore>();
        builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection("Admin"));
        builder.Services.AddHostedService<AdminSeeder>();
        builder.Services.Configure<GoogleAuthOptions>(builder.Configuration.GetSection("GoogleAuth"));
        return builder;
    } 
    
    public static IHostApplicationBuilder AddStorage(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<S3Options>(builder.Configuration.GetSection("S3"));
        builder.Services.Configure<UploadLimitsOptions>(builder.Configuration.GetSection("UploadLimits"));
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<UploadLimitsOptions>>().Value);
        builder.Services.Configure<CloudinarySettings>(builder.Configuration.GetSection("CloudinarySettings"));

        builder.Services.AddSingleton<S3Storage>();
        builder.Services.AddScoped<IFileRepository, S3FileRepository>();
        builder.Services.AddScoped<ICloudinaryService, CloudinaryService>();
        
        return builder;
    } 
    
    public static IHostApplicationBuilder AddPersistence(this IHostApplicationBuilder builder)
    {
        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
        
        builder.Services.AddScoped<IBoardRepository, BoardRepository>();
        builder.Services.AddScoped<IThumbnailRepository, ThumbnailRepository>();
        builder.Services.AddScoped<IWorldBoardRepository, WorldBoardRepository>();
        builder.Services.AddScoped<ILikeRepository, BoardLikeRepository>();
        builder.Services.AddScoped<IBoardBookmarkRepository, BoardBookmarkRepository>();
        builder.Services.AddScoped<IFollowRepository, UserFollowRepository>();
        builder.Services.AddScoped<ISitemapRepository, SitemapRepository>();
        builder.Services.AddScoped<IAdminAuditRepository, AdminAuditRepository>();
        builder.Services.AddScoped<IAdminBoardRepository, AdminBoardRepository>();

        return builder;
    }
    
    public static IHostApplicationBuilder AddBoardServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddScoped<ITagRepository, TagRepository>();
        builder.Services.AddScoped<TagService>();
        builder.Services.AddScoped<BoardService>();
        builder.Services.AddScoped<IBoardCollaboratorRepository, BoardCollaboratorRepository>();
        builder.Services.AddScoped<BoardCollaboratorService>();
        builder.Services.AddScoped<BoardThumbnailService>();
        builder.Services.AddScoped<WorldBoardService>();
        builder.Services.AddScoped<BookmarkService>();
        builder.Services.AddScoped<LikeService>();
        builder.Services.AddScoped<FollowService>();
        builder.Services.Configure<SitemapOptions>(builder.Configuration.GetSection("Sitemap"));
        builder.Services.AddScoped<SitemapService>();
        builder.Services.AddScoped<IAdminAuditor, AdminAuditor>();
        builder.Services.AddScoped<AdminService>();
        builder.Services.AddScoped<AdminBoardService>();
        // SitemapService needs the clock for the running month's World board
        builder.Services.TryAddSingleton(TimeProvider.System);

        // only needed for CachedPermissionService as internal
        builder.Services.AddScoped<PermissionService>();
        
        builder.Services.AddHybridCache(options =>
            {
                options.DefaultEntryOptions = new HybridCacheEntryOptions()
                {
                    Expiration = TimeSpan.FromMinutes(5),
                    LocalCacheExpiration = TimeSpan.FromSeconds(10),
                };
            }
        );
        
        builder.Services.AddScoped<CachedPermissionService>();
        builder.Services.AddScoped<IPermissionService>(
            sp => sp.GetRequiredService<CachedPermissionService>());
        builder.Services.AddScoped<IBoardAccessCache>(
            sp => sp.GetRequiredService<CachedPermissionService>());

        return builder;
    }
}
