using CO4029_BE.Application.Services;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Application.Abstractions;
using CO4029_BE.Infrastructure.Repository;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CO4029_BE.Tests.Fakes;

/// <summary>Wires the services under test to in-memory fakes.</summary>
public class TestBed
{
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero));
    public InMemoryOtpRepository Otps { get; } = new();
    public InMemoryUserRepository Users { get; } = new();
    public RecordingMailer Mailer { get; } = new();
    public FakeAuthGateway Auth { get; } = new();
    public MemoryCache Cache { get; } = new(new MemoryCacheOptions());
    public FakeAvatarStorage Avatars { get; } = new();
    public InMemoryCategoryRepository Categories { get; } = new();
    public InMemoryQuestionRepository Questions { get; } = new();
    public InMemoryAnswerRepository Answers { get; } = new();
    public InMemoryBuildingRepository Buildings { get; } = new();
    public InMemoryCampusRepository Campuses { get; } = new();
    public InMemoryFloorRepository Floors { get; } = new();
    public InMemoryRoomRepository Rooms { get; } = new();
    public InMemoryBuildingEntranceRepository Entrances { get; } = new();
    public InMemoryNavigationLogRepository NavigationLogs { get; } = new();
    public InMemoryErrorLogRepository ErrorLogs { get; } = new();
    public InMemoryFeedbackRepository Feedback { get; } = new();
    public InMemoryCampusEventRepository Events { get; } = new();
    public InMemoryContentChangeRequestRepository ChangeRequests { get; } = new();
    public InMemoryStaffAreaAssignmentRepository AreaAssignments { get; } = new();

    public OtpService Otp => new(Otps, Mailer, Cache, Time);
    public FakeCurrentUserResolver CurrentUser => new(Users);
    public AccountService Account => new(Users, Otp, Auth, CurrentUser);
    public AuthService AuthService => new(Users, Otp, Auth, CurrentUser);
    public AvatarService Avatar => new(Users, CurrentUser, Avatars);
    public QuestionService Support => new(Questions, Answers, Categories, Users, CurrentUser);
    public AreaAccessService AreaAccess => new(AreaAssignments, Buildings);
    public ChangeRequestService ChangeRequestService =>
        new(ChangeRequests, Buildings, Campuses, Users, CurrentUser, AreaAccess, Time);
    public CampusService Campus => new(Buildings, Campuses, CurrentUser, ChangeRequestService);
    public CampusLocationService Locations => new(Floors, Rooms, Buildings, CurrentUser, AreaAccess);
    public BuildingEntranceService EntranceService => new(Entrances, Buildings, CurrentUser, AreaAccess);
    public NavigationLogService NavigationLogService => new(NavigationLogs, Buildings, Rooms, Floors, Users, CurrentUser, Time);
    public NavigationStatisticsService Statistics =>
        new(NavigationLogs, Buildings, CurrentUser, Time, NullLogger<NavigationStatisticsService>.Instance);
    public ErrorLogService ErrorLogService => new(ErrorLogs, Users, CurrentUser, Time, NullLogger<ErrorLogService>.Instance);
    public FeedbackService FeedbackService =>
        new(Feedback, Buildings, Users, CurrentUser, Time, NullLogger<FeedbackService>.Instance);
    public CampusEventService EventService => new(Events, Buildings, Floors, Rooms, Users, CurrentUser, AreaAccess, Time);
    public AreaAssignmentService AreaAssignmentService =>
        new(AreaAssignments, Users, Campuses, Buildings, CurrentUser, AreaAccess, Time);
    public GuestChatService GuestChat => new(
        new ChatbotApiService(new HttpClient(), new ConfigurationBuilder().Build()), CurrentUser);

    /// <summary>Adds an Auth account and its profile row; returns the profile.</summary>
    public User AddUser(string email, string password = "secret123", bool active = true, string role = UserRoles.Customer)
    {
        var id = Auth.AddAccount(email, password);
        var user = new User { id = id, email = email, name = "Test", role = role, is_active = active };
        Users.Items[id] = user;
        return user;
    }

    public static string TokenFor(User user) => "token-" + user.id;

    public string TokenFor(string role, string? email = null) =>
        TokenFor(AddUser(email ?? $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@hcmut.edu.vn", role: role));

    /// <summary>Gives <paramref name="employee"/> a campus or a building, as an Admin would.</summary>
    public void Assign(User employee, string? campusId = null, string? buildingId = null)
    {
        var assignment = new StaffAreaAssignment
        {
            Id = Guid.NewGuid().ToString(), UserId = employee.id, CampusId = campusId, BuildingId = buildingId
        };
        AreaAssignments.Items[assignment.Id] = assignment;
    }

    /// <summary>Points the web app at these in-memory fakes instead of Supabase.</summary>
    public void ReplaceServices(IServiceCollection services)
    {
        void Use<TService>(TService instance) where TService : class
        {
            services.RemoveAll<TService>();
            services.AddSingleton(instance);
        }

        Use<IUserRepository>(Users);
        Use<IOtpCodeRepository>(Otps);
        Use<IBuildingRepository>(Buildings);
        Use<IFloorRepository>(Floors);
        Use<IRoomRepository>(Rooms);
        Use<ICampusRepository>(Campuses);
        Use<IBuildingEntranceRepository>(Entrances);
        Use<ICategoryRepository>(Categories);
        Use<IQuestionRepository>(Questions);
        Use<IAnswerRepository>(Answers);
        Use<INavigationLogRepository>(NavigationLogs);
        Use<IErrorLogRepository>(ErrorLogs);
        Use<IFeedbackRepository>(Feedback);
        Use<ICampusEventRepository>(Events);
        Use<IContentChangeRequestRepository>(ChangeRequests);
        Use<IStaffAreaAssignmentRepository>(AreaAssignments);
        Use<IAuthGateway>(Auth);
        Use<IOtpMailer>(Mailer);
        Use<TimeProvider>(Time);
        Use<IAvatarStorage>(Avatars);
        services.RemoveAll<ICurrentUserResolver>();
        services.AddScoped<ICurrentUserResolver, FakeCurrentUserResolver>();
    }
}
