using GameHub.Application.Common.Exceptions;
using GameHub.Application.Common.interfaces;
using GameHub.Application.Common.Models;
using GameHub.Application.DTOs.Auth;
using GameHub.Application.DTOs.Games;
using GameHub.Application.DTOs.Orders;
using GameHub.Domain.Entities;
using GameHub.Domain.Enums;
using GameHub.Infrastructure.Data;
using GameHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace GameHub.Infrastructure.Tests;

/// <summary>
/// Every test runs against SQL Server and Postgres, from the same code path.
/// The point is portability: if a query, a column type, a transaction or an index
/// only works on one provider, one of these runs fails.
/// </summary>
public class ProviderPortabilityTests
{
    public static TheoryData<DatabaseProvider> Providers => new()
    {
        DatabaseProvider.SqlServer,
        DatabaseProvider.Postgres
    };

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Migrations_apply_and_schema_is_queryable(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);

        Assert.Equal(provider == DatabaseProvider.Postgres, db.Context.Database.IsNpgsql());
        Assert.Empty(await db.Context.Games.ToListAsync());
        Assert.Equal(0, await db.Context.Users.CountAsync());
        Assert.Equal(0, await db.Context.Purchases.CountAsync());
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Game_image_list_roundtrips_and_soft_delete_hides_the_row(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var games = new GameService(db.Context);

        var created = await games.CreateGameAsync(new CreateGameRequest
        {
            Name = "Cyber Drift",
            Genre = "Racing",
            Platform = "PC",
            Price = 1299.99m,
            Rating = 4.5,
            Trailer = "https://example.test/trailer.mp4",
            Image = new List<string> { "cover.jpg", "screenshot-1.jpg" },
            Description = "A neon racer."
        });

        db.Context.ChangeTracker.Clear();
        var stored = await db.Context.Games.SingleAsync(g => g.Id == created.Id);
        Assert.Equal(new[] { "cover.jpg", "screenshot-1.jpg" }, stored.Image);
        Assert.Equal(1299.99m, stored.Price);

        await games.DeleteGameAsync(created.Id);
        db.Context.ChangeTracker.Clear();
        Assert.Null(await db.Context.Games.FirstOrDefaultAsync(g => g.Id == created.Id));
        Assert.True((await db.Context.Games.IgnoreQueryFilters().SingleAsync(g => g.Id == created.Id)).IsDeleted);
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Checkout_places_order_with_exact_money_and_clears_cart(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var user = await AddUserAsync(db.Context);
        var game = await AddGameAsync(db.Context, price: 19.99m);
        var address = await AddAddressAsync(db.Context, user.Id);

        await new CartService(db.Context).AddToCartAsync(user.Id, game.Id, quantity: 3);

        // tax is 10% of subtotal, rounded to 2dp - same math on both providers
        var order = await new OrderService(db.Context).PlaceOrderAsync(user.Id,
            new PlaceOrderRequest { AddressId = address.AddressId });

        Assert.Equal(59.97m, order.SubTotal);
        Assert.Equal(6.00m, order.Tax);
        Assert.Equal(65.97m, order.Total);
        Assert.Single(order.Items);

        db.Context.ChangeTracker.Clear();
        var stored = await db.Context.Purchases
            .Include(p => p.Items)
            .Include(p => p.ShippingAddress)
            .SingleAsync(p => p.OrderId == order.OrderId);

        Assert.Equal(59.97m, stored.SubTotal);
        Assert.Equal(6.00m, stored.Tax);
        Assert.Equal(65.97m, stored.Total);
        Assert.Equal(3, stored.Items.Single().Quantity);
        Assert.Equal(OrderStatus.Pending, stored.Status);
        Assert.Equal("Riverside 12", stored.ShippingAddress.AddressLine1); // json column roundtrip
        Assert.Equal("+15550100", stored.ShippingAddress.Phone);

        Assert.Empty(await db.Context.CartItems.Where(c => c.UserId == user.Id).ToListAsync());
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Out_of_stock_checkout_rolls_back_and_keeps_the_cart(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var user = await AddUserAsync(db.Context);
        var game = await AddGameAsync(db.Context, price: 10m);
        var address = await AddAddressAsync(db.Context, user.Id);

        await new CartService(db.Context).AddToCartAsync(user.Id, game.Id, quantity: 1);

        game.InStock = false;
        await db.Context.SaveChangeAsync();
        db.Context.ChangeTracker.Clear();

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            new OrderService(db.Context).PlaceOrderAsync(user.Id,
                new PlaceOrderRequest { AddressId = address.AddressId }));

        db.Context.ChangeTracker.Clear();
        Assert.Equal(0, await db.Context.Purchases.CountAsync());
        Assert.Equal(1, await db.Context.CartItems.CountAsync(c => c.UserId == user.Id));
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Admin_dashboard_aggregates_money_and_daily_sales(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var user = await AddUserAsync(db.Context);
        var today = DateTime.UtcNow.Date;
        var yesterday = today.AddDays(-1);

        db.Context.Purchases.AddRange(
            NewPurchase(user.Id, OrderStatus.Confirmed, total: 25.50m, orderDate: yesterday),
            NewPurchase(user.Id, OrderStatus.Confirmed, total: 14.25m, orderDate: today.AddHours(1)),
            NewPurchase(user.Id, OrderStatus.Cancelled, total: 99.99m, orderDate: today.AddHours(2)));
        await db.Context.SaveChangeAsync();

        var stats = await new AdminService(db.Context).GetDashboardStatsAsync();

        Assert.Equal(3, stats.TotalOrders);
        Assert.Equal(39.75m, stats.TotalRevenue); // cancelled money is not revenue
        Assert.Equal(2, stats.OrderStatusDistribution.Single(s => s.Status == nameof(OrderStatus.Confirmed)).Count);
        Assert.Equal(1, stats.OrderStatusDistribution.Single(s => s.Status == nameof(OrderStatus.Cancelled)).Count);
        Assert.Equal(39.75m, stats.Last7DaysSales.Sum(s => s.Amount));
        Assert.Equal(yesterday, stats.Last7DaysSales.First().Date.Date);
        Assert.Equal(25.50m, stats.Last7DaysSales.First().Amount);
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Admin_user_detail_returns_counts_and_spend_without_a_stored_procedure(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var user = await AddUserAsync(db.Context);
        await AddAddressAsync(db.Context, user.Id);
        await AddAddressAsync(db.Context, user.Id);

        db.Context.Purchases.AddRange(
            NewPurchase(user.Id, OrderStatus.Confirmed, total: 40.00m, orderDate: DateTime.UtcNow),
            NewPurchase(user.Id, OrderStatus.Pending, total: 12.50m, orderDate: DateTime.UtcNow));
        await db.Context.SaveChangeAsync();

        var admin = new AdminService(db.Context);
        var detail = await admin.GetUserDetailAsync(user.Id);

        Assert.NotNull(detail);
        Assert.Equal(user.Email, detail!.Email);
        Assert.Equal(nameof(Role.User), detail.Role);
        Assert.Equal(2, detail.AddressCount);
        Assert.Equal(2, detail.OrderCount);
        Assert.Equal(52.50m, detail.TotalSpent);

        await admin.DeleteUserAsync(user.Id);
        Assert.Null(await admin.GetUserDetailAsync(user.Id)); // soft-deleted = gone
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Email_is_unique_case_insensitively_but_soft_delete_frees_it(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);

        db.Context.Users.Add(NewUser("Shop@Example.com"));
        await db.Context.SaveChangeAsync();

        db.Context.Users.Add(NewUser("shop@example.com"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.Context.SaveChangeAsync());
        db.Context.ChangeTracker.Clear();

        var original = await db.Context.Users.SingleAsync(u => u.Email == "Shop@Example.com");
        original.IsDeleted = true;
        original.DeletedAt = DateTime.UtcNow;
        await db.Context.SaveChangeAsync();
        db.Context.ChangeTracker.Clear();

        db.Context.Users.Add(NewUser("SHOP@example.com"));
        await db.Context.SaveChangeAsync(); // re-registration after soft delete
        Assert.Equal(2, await db.Context.Users.CountAsync());
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Auth_registration_and_login_treat_email_case_insensitively(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:SecretKey"] = "integration-test-secret-key-minimum-32-chars!",
                ["JwtSettings:Issuer"] = "GameHubApi.Tests",
                ["JwtSettings:Audience"] = "GameHubApi.Tests",
                ["JwtSettings:AccessTokenExpirationMinutes"] = "15",
                ["JwtSettings:RefreshTokenExpirationDays"] = "7"
            })
            .Build();

        var auth = new AuthService(db.Context, new TokenService(configuration), new AnonymousCurrentUser());

        var register = await auth.RegisterAsync(new RegisterRequest
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "Ada@Example.com",
            Phone = "5550100",
            Password = "Sup3rSecret!",
            ConfirmPassword = "Sup3rSecret!"
        });
        Assert.True(register.Success, register.Message);
        Assert.False(string.IsNullOrWhiteSpace(register.Data!.AccessToken));

        var duplicate = await auth.RegisterAsync(new RegisterRequest
        {
            FirstName = "Ada",
            LastName = "Lovelace",
            Email = "ada@example.com",
            Phone = "5550100",
            Password = "Sup3rSecret!",
            ConfirmPassword = "Sup3rSecret!"
        });
        Assert.False(duplicate.Success);

        var login = await auth.LoginAsync(new LoginRequest { Email = "ADA@EXAMPLE.COM", Password = "Sup3rSecret!" });
        Assert.True(login.Success, login.Message);
        Assert.Equal("Ada@Example.com", login.Data!.Email);
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Retrying_execution_strategy_supports_user_initiated_transactions(DatabaseProvider provider)
    {
        // Both providers enable retrying execution strategies; those reject
        // BeginTransaction() outside the strategy. This is the pattern the
        // checkout and Razorpay payment paths rely on.
        await using var db = await TestDatabase.CreateAsync(provider);
        var strategy = db.Context.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Context.Database.BeginTransactionAsync();
            try
            {
                db.Context.Users.Add(NewUser("tx@example.com"));
                await db.Context.SaveChangeAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        });

        db.Context.ChangeTracker.Clear();
        Assert.Equal(1, await db.Context.Users.CountAsync());
    }

    [SkippableTheory]
    [MemberData(nameof(Providers))]
    public async Task Admin_listing_search_and_date_filters_translate_on_both_providers(DatabaseProvider provider)
    {
        await using var db = await TestDatabase.CreateAsync(provider);
        var user = await AddUserAsync(db.Context);
        var game = await AddGameAsync(db.Context, price: 42m);
        var purchase = NewPurchase(user.Id, OrderStatus.Confirmed, total: 42m, orderDate: DateTime.UtcNow);
        db.Context.Purchases.Add(purchase);
        await db.Context.SaveChangeAsync();

        var admin = new AdminService(db.Context);

        // uuid -> text search is a translation that easily breaks per provider
        var byOrderId = await admin.GetOrdersAsync(new AdminQueryParameters
        {
            Search = purchase.OrderId.ToString("N")[..8],
            PageSize = 10
        });
        Assert.Single(byOrderId.Items);

        // Unspecified-kind DateTime parameters (what query strings produce)
        var byDate = await admin.GetOrdersAsync(new AdminQueryParameters
        {
            FromDate = new DateTime(2020, 1, 1),
            ToDate = new DateTime(2100, 1, 1),
            PageSize = 10
        });
        Assert.Single(byDate.Items);

        var users = await admin.GetUsersAsync(new AdminQueryParameters
        {
            Search = user.Email[..10],
            Role = nameof(Role.User),
            Status = nameof(AccountStatus.Active),
            FromDate = new DateTime(2020, 1, 1),
            PageSize = 10
        });
        Assert.Contains(users.Items, u => u.Email == user.Email);

        // game catalog filters (ToLower/Contains -> LIKE/lower())
        var games = new GameService(db.Context);
        var filtered = await games.GetGameAsync(new QueryParameters { Search = game.Name[..12], PageSize = 10 });
        Assert.Contains(filtered.Items, g => g.Id == game.Id);

        var byGenre = await games.GetGameAsync(new QueryParameters { Genre = "rpg", Platform = "pc", PageSize = 10 });
        Assert.Contains(byGenre.Items, g => g.Id == game.Id);
    }

    // ---------------- helpers ----------------

    private static User NewUser(string email) => new()
    {
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = email,
        Phone = "5550100",
        PasswordHash = PasswordHasher.Hash("Sup3rSecret!"),
        Role = Role.User,
        AccountStatus = AccountStatus.Active
    };

    private static async Task<User> AddUserAsync(AppDbContext context)
    {
        var user = NewUser($"user-{Guid.NewGuid():N}@example.com");
        context.Users.Add(user);
        await context.SaveChangeAsync();
        return user;
    }

    private static async Task<Game> AddGameAsync(AppDbContext context, decimal price)
    {
        var game = new Game
        {
            Name = $"Game {Guid.NewGuid():N}",
            Genre = "RPG",
            Platform = "PC",
            Price = price,
            Rating = 4.2m,
            InStock = true,
            Trailer = "https://example.test/t.mp4",
            Image = new List<string> { "cover.jpg" },
            Description = "test"
        };
        context.Games.Add(game);
        await context.SaveChangeAsync();
        return game;
    }

    private static async Task<Address> AddAddressAsync(AppDbContext context, int userId)
    {
        var address = new Address
        {
            UserId = userId,
            FullName = "Ada Lovelace",
            AddressLine1 = "Riverside 12",
            AddressLine2 = "Floor 3",
            City = "Bengaluru",
            State = "KA",
            ZipCode = "560001",
            Country = "IN",
            Phone = "+15550100",
            IsDefault = true
        };
        context.Address.Add(address);
        await context.SaveChangeAsync();
        return address;
    }

    private static Purchase NewPurchase(int userId, OrderStatus status, decimal total, DateTime orderDate) => new()
    {
        UserId = userId,
        Status = status,
        PaymentMethod = PaymentMethod.Razorpay,
        OrderDate = orderDate,
        SubTotal = total,
        Tax = 0m,
        Total = total,
        ShippingAddress = new PurchaseShippingAddress
        {
            FullName = "Ada Lovelace",
            AddressLine1 = "Riverside 12",
            City = "Bengaluru",
            State = "KA",
            ZipCode = "560001",
            Country = "IN",
            Phone = "+15550100"
        }
    };

    private sealed class AnonymousCurrentUser : ICurrentUserService
    {
        public int? UserId => null;
        public string? Email => null;
        public string? Role => null;
    }
}
