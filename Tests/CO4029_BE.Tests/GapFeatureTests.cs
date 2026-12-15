using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Application.Exceptions;
using CO4029_BE.Application.Services;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.Tests.Fakes;
using CO4029_BE.Utils;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CO4029_BE.Tests;

/// <summary>Shared fixture: two campuses, three buildings, one floor with a room.</summary>
public abstract class GapFeatureTestBase
{
    protected readonly TestBed bed = new();
    protected DateTimeOffset Now => bed.Time.GetUtcNow();

    protected GapFeatureTestBase()
    {
        bed.Campuses.Items["lt"] = new Campus { Id = "lt", Name = "Lý Thường Kiệt" };
        bed.Campuses.Items["da"] = new Campus { Id = "da", Name = "Dĩ An" };
        bed.Buildings.Items["b9"] = new Building { ID = "b9", Name = "B9", CampusId = "lt", UserId = "creator" };
        bed.Buildings.Items["a4"] = new Building { ID = "a4", Name = "A4", CampusId = "lt" };
        bed.Buildings.Items["h6"] = new Building { ID = "h6", Name = "H6", CampusId = "da" };
        bed.Floors.Items["f1"] = new Floor { Id = "f1", BuildingId = "b9", FloorNumber = 1 };
        bed.Rooms.Items["r101"] = new Room { Id = "r101", FloorId = "f1", RoomCode = "B9-101" };
        bed.Floors.Items["h6f1"] = new Floor { Id = "h6f1", BuildingId = "h6", FloorNumber = 1 };
        bed.Rooms.Items["h6-101"] = new Room { Id = "h6-101", FloorId = "h6f1", RoomCode = "H6-101" };
    }

    protected User Employee(string? campusId = null, string? buildingId = null)
    {
        var user = bed.AddUser($"nv-{Guid.NewGuid():N}@hcmut.edu.vn", role: UserRoles.Employee);
        if (campusId != null || buildingId != null)
            bed.Assign(user, campusId, buildingId);
        return user;
    }

    protected string AdminToken() => bed.TokenFor(UserRoles.Admin);
}

public class InputRulesTests
{
    [Theory]
    [InlineData("2bd2c1a4-6a3e-4f43-9a51-0c4f7b1d2e3f", "2bd2c1a4-6a3e-4f43-9a51-0c4f7b1d2e3f")]
    [InlineData(" 2BD2C1A4-6A3E-4F43-9A51-0C4F7B1D2E3F ", "2bd2c1a4-6a3e-4f43-9a51-0c4f7b1d2e3f")]
    [InlineData("not-a-uuid", null)]
    [InlineData("{2bd2c1a4-6a3e-4f43-9a51-0c4f7b1d2e3f}", null)]
    [InlineData("2bd2c1a46a3e4f439a510c4f7b1d2e3f", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Guest_id_header_accepts_only_uuids(string? header, string? expected)
    {
        Assert.Equal(expected, GuestIdentity.Parse(header));
        Assert.Null(GuestIdentity.Parse(new string('a', 65)));
    }

    [Fact]
    public void Period_defaults_to_the_last_30_days_and_dates_mean_vietnam_days()
    {
        var now = new DateTime(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
        var defaults = ReportingPeriod.Resolve(null, null, now);
        Assert.Equal(now, defaults.ToUtc);
        Assert.Equal(now.AddDays(-30), defaults.FromUtc);

        var days = ReportingPeriod.Resolve("2026-12-01", "2026-12-15", now);
        Assert.Equal(new DateTime(2026, 11, 30, 17, 0, 0, DateTimeKind.Utc), days.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 15, 17, 0, 0, DateTimeKind.Utc), days.ToUtc);
        Assert.Equal(15, VietnamTime.Days(days.FromUtc, days.ToUtc).Count());

        var exact = ReportingPeriod.Resolve("2026-12-14T00:00:00Z", "2026-12-15T03:00:00+07:00", now);
        Assert.Equal(new DateTime(2026, 12, 14, 20, 0, 0, DateTimeKind.Utc), exact.ToUtc);
    }

    [Theory]
    [InlineData("2026-12-15", "2026-12-01")]
    [InlineData("2025-01-01", "2026-12-01")]
    [InlineData("yesterday", null)]
    public void Invalid_periods_are_rejected(string from, string? to)
    {
        Assert.Throws<ArgumentException>(() => ReportingPeriod.Resolve(from, to, DateTime.UtcNow));
    }

    [Fact]
    public async Task Page_reader_reads_past_the_1000_row_limit_and_stops_at_the_cap()
    {
        var rows = Enumerable.Range(0, 2500).ToList();
        var requests = new List<(int From, int To)>();
        Task<List<int>> Server(int from, int to, int serverCap)
        {
            requests.Add((from, to));
            var count = Math.Min(to - from + 1, serverCap);
            return Task.FromResult(rows.Skip(from).Take(count).ToList());
        }

        var all = await PageReader.ReadAllAsync<int>((f, t) => Server(f, t, 1000), 100_000);
        Assert.Equal(rows, all.Items);
        Assert.False(all.Truncated);
        Assert.All(requests, r => Assert.True(r.To - r.From + 1 <= 1000));

        // A server that answers fewer rows than asked for does not end the read early.
        var smallPages = await PageReader.ReadAllAsync<int>((f, t) => Server(f, t, 300), 100_000);
        Assert.Equal(2500, smallPages.Items.Count);

        var capped = await PageReader.ReadAllAsync<int>((f, t) => Server(f, t, 1000), 2000);
        Assert.Equal(2000, capped.Items.Count);
        Assert.True(capped.Truncated);

        var exact = await PageReader.ReadAllAsync<int>((f, t) => Server(f, t, 1000), 2500);
        Assert.False(exact.Truncated);
    }
}

public class AreaRuleTests : GapFeatureTestBase
{
    private static CreateFloorRequest Floor(int number) => new() { FloorNumber = number, Name = $"Tầng {number}" };

    [Fact]
    public async Task Admin_manages_every_building()
    {
        var admin = AdminToken();
        Assert.NotNull(await bed.Locations.CreateFloor("h6", Floor(2), admin));
        Assert.NotNull(await bed.EntranceService.CreateEntrance("a4",
            new EntranceRequest { Name = "Cổng", Latitude = 10.77, Longitude = 106.65 }, admin));
    }

    [Fact]
    public async Task Employee_with_the_building_assigned_manages_only_that_building()
    {
        var token = TestBed.TokenFor(Employee(buildingId: "b9"));
        await bed.Locations.CreateFloor("b9", Floor(2), token);
        await bed.Locations.CreateRoom("f1", new CreateRoomRequest { RoomCode = "B9-102" }, token);
        await bed.Locations.UpdateRoom("r101", new UpdateRoomRequest { Name = "Phòng họp" }, token);

        var denied = await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Locations.CreateFloor("a4", Floor(2), token));
        Assert.Equal(AreaAccessService.OutsideAreaMessage, denied.Message);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Locations.DeleteRoom("h6-101", token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Locations.DeleteFloor("h6f1", token));
        Assert.True(bed.Rooms.Items.ContainsKey("h6-101"));
    }

    [Fact]
    public async Task Employee_with_the_campus_assigned_manages_all_its_buildings()
    {
        var token = TestBed.TokenFor(Employee(campusId: "lt"));
        await bed.Locations.CreateFloor("b9", Floor(3), token);
        await bed.Locations.CreateFloor("a4", Floor(1), token);
        var gate = await bed.EntranceService.CreateEntrance("a4",
            new EntranceRequest { Name = "Cổng A4", Latitude = 10.77, Longitude = 106.65 }, token);
        await bed.EntranceService.UpdateEntrance(gate.Id!, new EntranceRequest { SortOrder = 2 }, token);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Locations.CreateFloor("h6", Floor(2), token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.EntranceService.CreateEntrance("h6",
            new EntranceRequest { Name = "x", Latitude = 10, Longitude = 106 }, token));
    }

    [Fact]
    public async Task Unassigned_employee_manages_nothing_but_still_reads()
    {
        var token = TestBed.TokenFor(Employee());
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Locations.CreateFloor("b9", Floor(2), token));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.Locations.UpdateFloor("f1", new UpdateFloorRequest { Name = "x" }, token));
        Assert.Single(await bed.Locations.GetFloors("b9", token));
        Assert.Equal(3, (await bed.Campus.GetAllBuildings(token)).Count());
    }

    [Fact]
    public async Task My_areas_lists_assignments_and_admin_flag()
    {
        var employee = Employee(campusId: "lt");
        bed.Assign(employee, buildingId: "h6");
        var mine = await bed.AreaAssignmentService.GetMyAreasAsync(TestBed.TokenFor(employee));
        Assert.False(mine.IsAdmin);
        Assert.Equal(new[] { "lt" }, mine.CampusIds);
        Assert.Equal(new[] { "h6" }, mine.BuildingIds);

        Assert.True((await bed.AreaAssignmentService.GetMyAreasAsync(AdminToken())).IsAdmin);
        var customer = await bed.AreaAssignmentService.GetMyAreasAsync(bed.TokenFor(UserRoles.Customer));
        Assert.False(customer.IsAdmin);
        Assert.Empty(customer.CampusIds);
    }

    [Fact]
    public async Task Assignments_need_an_active_employee_one_target_and_no_duplicate()
    {
        var admin = AdminToken();
        var employee = Employee();
        var customer = bed.AddUser("sv@hcmut.edu.vn");
        var off = bed.AddUser("off@hcmut.edu.vn", active: false, role: UserRoles.Employee);

        await Assert.ThrowsAsync<ArgumentException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = employee.id, CampusId = "lt", BuildingId = "b9" }));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = employee.id }));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = customer.id, CampusId = "lt" }));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = off.id, CampusId = "lt" }));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = employee.id, BuildingId = "nowhere" }));

        var created = await bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = employee.id, CampusId = "lt" });
        Assert.Equal("Lý Thường Kiệt", created.CampusName);
        Assert.Equal(employee.email, created.UserEmail);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bed.AreaAssignmentService.CreateAsync(admin,
            new AreaAssignmentRequest { UserId = employee.id, CampusId = "lt" }));

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.AreaAssignmentService.GetAsync(TestBed.TokenFor(employee), null));
        Assert.True(await bed.AreaAssignmentService.DeleteAsync(admin, created.Id!));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => bed.AreaAssignmentService.DeleteAsync(admin, created.Id!));
    }
}

public class ChangeRequestTests : GapFeatureTestBase
{
    [Fact]
    public async Task Employee_building_edit_becomes_a_request_and_admin_approval_applies_it()
    {
        var employee = Employee(buildingId: "b9");
        var token = TestBed.TokenFor(employee);

        var result = await bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "B9 mới", Latitude = 10.5 }, token, "b9");
        Assert.True(result.IsPendingReview);
        Assert.Null(result.Building);
        var request = result.ChangeRequest!;
        Assert.Equal(ChangeRequestStatuses.Pending, request.Status);
        Assert.Equal(ChangeRequestActions.Update, request.Action);
        Assert.Equal("b9", request.EntityId);
        Assert.Equal("B9", request.EntityName);
        Assert.Equal("B9 mới", request.Payload.Name);
        Assert.Null(request.Payload.Content);
        Assert.Equal("B9", request.Previous!.Name);
        Assert.Equal(employee.id, request.RequestedById);
        Assert.Equal("B9", bed.Buildings.Items["b9"].Name);

        var reviewed = await bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest { Approve = true });
        Assert.Equal(ChangeRequestStatuses.Approved, reviewed.Status);
        Assert.NotNull(reviewed.ReviewedAt);
        var building = bed.Buildings.Items["b9"];
        Assert.Equal("B9 mới", building.Name);
        Assert.Equal(10.5, building.Latitude);
        Assert.Equal("lt", building.CampusId);
        Assert.Equal("creator", building.UserId);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest { Approve = true }));
    }

    [Fact]
    public async Task Employee_outside_the_area_cannot_request_and_cannot_delete()
    {
        var token = TestBed.TokenFor(Employee(campusId: "da"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "x" }, token, "b9"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.Campus.DeleteBuilding("h6", token));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "x" }, token, "missing"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Campus.UpdateBuilding(new UpdateBuildingRequest(), token, "h6"));
        Assert.Empty(bed.ChangeRequests.Items);
        Assert.True(await bed.Campus.DeleteBuilding("h6", AdminToken()));
    }

    [Fact]
    public async Task Create_request_needs_the_campus_assigned_and_approval_sets_the_requester_as_owner()
    {
        var employee = Employee(campusId: "da");
        var token = TestBed.TokenFor(employee);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.Campus.CreateBuilding(new CreateBuildingRequest { Name = "C5", CampusId = "lt" }, token));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Campus.CreateBuilding(new CreateBuildingRequest { Name = " ", CampusId = "da" }, token));

        var result = await bed.Campus.CreateBuilding(new CreateBuildingRequest { Name = "H7", CampusId = "da" }, token);
        var request = result.ChangeRequest!;
        Assert.Equal(ChangeRequestActions.Create, request.Action);
        Assert.Null(request.EntityId);
        Assert.Equal("H7", request.EntityName);
        Assert.Equal(3, bed.Buildings.Items.Count);

        var approved = await bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!,
            new ReviewRequest { Approve = true, Note = "OK" });
        var building = bed.Buildings.Items[approved.EntityId!];
        Assert.Equal("H7", building.Name);
        Assert.Equal("da", building.CampusId);
        Assert.Equal(employee.id, building.UserId);
    }

    [Fact]
    public async Task Reject_needs_a_note_and_only_admins_review()
    {
        var token = TestBed.TokenFor(Employee(buildingId: "b9"));
        var request = (await bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Content = "x" }, token, "b9")).ChangeRequest!;

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.ChangeRequestService.ReviewAsync(token, request.Id!, new ReviewRequest { Approve = true }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest { Approve = false, Note = "  " }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest()));

        var rejected = await bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!,
            new ReviewRequest { Approve = false, Note = "Thiếu nguồn" });
        Assert.Equal(ChangeRequestStatuses.Rejected, rejected.Status);
        Assert.Equal("Thiếu nguồn", rejected.ReviewNote);
        Assert.Null(bed.Buildings.Items["b9"].Content);
    }

    [Fact]
    public async Task Requester_cancels_a_pending_request_only()
    {
        var token = TestBed.TokenFor(Employee(buildingId: "b9"));
        var request = (await bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "x" }, token, "b9")).ChangeRequest!;

        var other = TestBed.TokenFor(Employee(buildingId: "b9"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.ChangeRequestService.CancelAsync(other, request.Id!));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.ChangeRequestService.GetByIdAsync(other, request.Id!));
        Assert.Empty(await bed.ChangeRequestService.GetAsync(other, null));

        var cancelled = await bed.ChangeRequestService.CancelAsync(token, request.Id!);
        Assert.Equal(ChangeRequestStatuses.Cancelled, cancelled.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bed.ChangeRequestService.CancelAsync(token, request.Id!));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest { Approve = true }));

        Assert.Single(await bed.ChangeRequestService.GetAsync(token, ChangeRequestStatuses.Cancelled));
        Assert.Single(await bed.ChangeRequestService.GetAsync(AdminToken(), null));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.ChangeRequestService.GetAsync(bed.TokenFor(UserRoles.Customer), null));
    }

    [Fact]
    public async Task Approving_an_update_of_a_deleted_building_is_a_conflict_and_rejects_the_request()
    {
        var token = TestBed.TokenFor(Employee(buildingId: "a4"));
        var request = (await bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "A4 mới" }, token, "a4")).ChangeRequest!;
        await bed.Campus.DeleteBuilding("a4", AdminToken());

        var conflict = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.ChangeRequestService.ReviewAsync(AdminToken(), request.Id!, new ReviewRequest { Approve = true }));
        Assert.Equal(ChangeRequestService.BuildingDeletedNote, conflict.Message);
        var stored = bed.ChangeRequests.Items[request.Id!];
        Assert.Equal(ChangeRequestStatuses.Rejected, stored.Status);
        Assert.Equal("Tòa nhà đã bị xóa", stored.ReviewNote);
    }

    [Fact]
    public async Task Admin_building_writes_still_apply_directly()
    {
        var admin = AdminToken();
        var created = await bed.Campus.CreateBuilding(new CreateBuildingRequest { Name = "C6", CampusId = "lt" }, admin);
        Assert.False(created.IsPendingReview);
        Assert.Equal("C6", created.Building!.Name);
        var updated = await bed.Campus.UpdateBuilding(new UpdateBuildingRequest { Name = "C6b" }, admin, created.Building.Id!);
        Assert.Equal("C6b", updated.Building!.Name);
        Assert.Empty(bed.ChangeRequests.Items);
    }
}

public class CampusEventTests : GapFeatureTestBase
{
    private CampusEventRequest Event(string buildingId = "b9", string? roomId = null, bool? publish = null,
        int startInHours = 24, int hours = 2) => new()
    {
        Title = "Ngày hội việc làm",
        BuildingId = buildingId,
        RoomId = roomId,
        StartTime = Now.UtcDateTime.AddHours(startInHours),
        EndTime = Now.UtcDateTime.AddHours(startInHours + hours),
        Publish = publish
    };

    [Fact]
    public async Task Draft_submit_review_and_edit_cycle()
    {
        var employee = TestBed.TokenFor(Employee(buildingId: "b9"));
        var admin = AdminToken();

        var created = await bed.EventService.CreateAsync(employee, Event(roomId: "r101", publish: true));
        Assert.Equal(CampusEventStatuses.Draft, created.Status);
        Assert.Equal("B9", created.BuildingName);
        Assert.Equal("B9-101", created.RoomCode);
        Assert.Equal("Test", created.CreatedByName);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.EventService.ReviewAsync(admin, created.Id!, new ReviewRequest { Approve = true }));
        var pending = await bed.EventService.SubmitAsync(employee, created.Id!);
        Assert.Equal(CampusEventStatuses.PendingReview, pending.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bed.EventService.SubmitAsync(employee, created.Id!));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.EventService.ReviewAsync(employee, created.Id!, new ReviewRequest { Approve = true }));

        var published = await bed.EventService.ReviewAsync(admin, created.Id!, new ReviewRequest { Approve = true });
        Assert.Equal(CampusEventStatuses.Published, published.Status);
        Assert.Single(await bed.EventService.GetUpcomingAsync(null, null, 30));

        var edited = await bed.EventService.UpdateAsync(employee, created.Id!, Event(startInHours: 48));
        Assert.Equal(CampusEventStatuses.Draft, edited.Status);
        Assert.Empty(await bed.EventService.GetUpcomingAsync(null, null, 30));

        await bed.EventService.SubmitAsync(employee, created.Id!);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.EventService.ReviewAsync(admin, created.Id!, new ReviewRequest { Approve = false }));
        var rejected = await bed.EventService.ReviewAsync(admin, created.Id!,
            new ReviewRequest { Approve = false, Note = "Trùng lịch" });
        Assert.Equal(CampusEventStatuses.Rejected, rejected.Status);
        Assert.Equal("Trùng lịch", rejected.ReviewNote);
        Assert.Equal(CampusEventStatuses.PendingReview, (await bed.EventService.SubmitAsync(employee, created.Id!)).Status);
    }

    [Fact]
    public async Task Admin_can_publish_directly_and_admin_edits_keep_the_status()
    {
        var admin = AdminToken();
        var created = await bed.EventService.CreateAsync(admin, Event("h6", publish: true));
        Assert.Equal(CampusEventStatuses.Published, created.Status);
        Assert.NotNull(created.ReviewedByName);
        var edited = await bed.EventService.UpdateAsync(admin, created.Id!, Event("h6", startInHours: 5));
        Assert.Equal(CampusEventStatuses.Published, edited.Status);
        Assert.Equal(CampusEventStatuses.Draft, (await bed.EventService.CreateAsync(admin, Event("h6"))).Status);
    }

    [Fact]
    public async Task Events_follow_the_area_rule_and_validate_input()
    {
        var employee = TestBed.TokenFor(Employee(campusId: "lt"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.EventService.CreateAsync(employee, Event("h6")));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.EventService.CreateAsync(employee, Event(roomId: "h6-101")));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.EventService.CreateAsync(employee, Event(hours: 0)));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.EventService.CreateAsync(employee, Event("missing")));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.EventService.CreateAsync(employee,
            new CampusEventRequest { Title = new string('x', 201), BuildingId = "b9", StartTime = Now.UtcDateTime, EndTime = Now.UtcDateTime.AddHours(1) }));

        var created = await bed.EventService.CreateAsync(employee, Event("a4"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.EventService.UpdateAsync(employee, created.Id!, Event("h6")));
        var outsider = TestBed.TokenFor(Employee(campusId: "da"));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.EventService.DeleteAsync(outsider, created.Id!));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.EventService.SubmitAsync(outsider, created.Id!));
        Assert.Single(await bed.EventService.GetAsync(outsider, null, null, null, null));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.EventService.GetAsync(bed.TokenFor(UserRoles.Customer), null, null, null, null));

        Assert.True(await bed.EventService.DeleteAsync(employee, created.Id!));
        Assert.Empty(bed.Events.Items);
    }

    [Fact]
    public async Task Upcoming_lists_published_events_not_over_within_the_window()
    {
        var admin = AdminToken();
        var now = Now.UtcDateTime;
        async Task<string> Published(string title, DateTime start, DateTime end, string building = "b9")
        {
            var e = await bed.EventService.CreateAsync(admin, new CampusEventRequest
            {
                Title = title, BuildingId = building, StartTime = start, EndTime = end, Publish = true
            });
            return e.Id!;
        }

        await Published("Đang diễn ra", now.AddHours(-1), now.AddHours(1));
        await Published("Đã xong", now.AddHours(-3), now.AddHours(-2));
        await Published("Tuần sau", now.AddDays(7), now.AddDays(7).AddHours(1), "h6");
        await Published("Xa", now.AddDays(40), now.AddDays(40).AddHours(1));
        await bed.EventService.CreateAsync(admin, Event());

        var upcoming = (await bed.EventService.GetUpcomingAsync(null, null, 30)).ToList();
        Assert.Equal(new[] { "Đang diễn ra", "Tuần sau" }, upcoming.Select(e => e.Title));
        Assert.True(upcoming[0].IsHappeningNow);
        Assert.False(upcoming[1].IsHappeningNow);
        Assert.Null(upcoming[0].CreatedByName);
        Assert.Equal(new[] { "Tuần sau" }, (await bed.EventService.GetUpcomingAsync(null, "h6", 30)).Select(e => e.Title));
        Assert.Equal(3, (await bed.EventService.GetUpcomingAsync(null, null, 90)).Count());
        await Assert.ThrowsAsync<ArgumentException>(() => bed.EventService.GetUpcomingAsync(null, null, 91));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bed.EventService.GetUpcomingAsync("garbage", null, 30));
    }
}

public class NavigationLogTests : GapFeatureTestBase
{
    private static readonly string GuestId = "2bd2c1a4-6a3e-4f43-9a51-0c4f7b1d2e3f";

    private static NavigationLogRequest Log(string type = NavigationEventTypes.NavigationStart, string? session = "s1") => new()
    {
        EventType = type, SessionId = session, DestinationName = "Tòa B9", BuildingId = "b9", Platform = "Android"
    };

    [Fact]
    public async Task Guests_are_stored_with_their_guest_id_and_users_with_their_account()
    {
        var guest = await bed.NavigationLogService.CreateAsync(Log(), null, GuestId);
        var stored = bed.NavigationLogs.Items[guest.Id!];
        Assert.Null(stored.UserId);
        Assert.Equal(GuestId, stored.GuestId);
        Assert.Equal(Now, stored.CreatedAt);

        var user = bed.AddUser("sv@hcmut.edu.vn");
        var signed = await bed.NavigationLogService.CreateAsync(Log(), TestBed.TokenFor(user), GuestId);
        Assert.Equal(user.id, bed.NavigationLogs.Items[signed.Id!].UserId);
        Assert.Null(bed.NavigationLogs.Items[signed.Id!].GuestId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bed.NavigationLogService.CreateAsync(Log(), "garbage", null));
        Assert.Equal(2, bed.NavigationLogs.Items.Count);
    }

    [Fact]
    public async Task Logs_are_validated_and_stale_ids_are_dropped()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.CreateAsync(Log("Teleport"), null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.CreateAsync(
            new NavigationLogRequest { EventType = "Search", DestinationName = " " }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.CreateAsync(
            new NavigationLogRequest { EventType = "Search", DestinationName = new string('x', 201) }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.CreateAsync(
            new NavigationLogRequest { EventType = "NavigationArrive", DestinationName = "B9", DistanceMeters = -1 }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.CreateAsync(
            new NavigationLogRequest { EventType = "NavigationArrive", DestinationName = "B9", DurationSeconds = double.NaN }, null, null));
        Assert.Empty(bed.NavigationLogs.Items);

        var stale = await bed.NavigationLogService.CreateAsync(new NavigationLogRequest
        {
            EventType = "navigationstart", DestinationName = " Tòa X ", BuildingId = "gone", RoomId = "gone",
            Query = "ignored", Platform = "Windows Phone"
        }, null, null);
        var row = bed.NavigationLogs.Items[stale.Id!];
        Assert.Equal(NavigationEventTypes.NavigationStart, row.EventType);
        Assert.Equal("Tòa X", row.DestinationName);
        Assert.Null(row.BuildingId);
        Assert.Null(row.RoomId);
        Assert.Null(row.Query);
        Assert.Equal(ClientPlatforms.Other, row.Platform);

        var room = await bed.NavigationLogService.CreateAsync(new NavigationLogRequest
        {
            EventType = "Search", DestinationName = "B9-101", RoomId = "r101", Query = " B9 ", Platform = "ios"
        }, null, null);
        var roomRow = bed.NavigationLogs.Items[room.Id!];
        Assert.Equal("b9", roomRow.BuildingId);
        Assert.Equal("B9", roomRow.Query);
        Assert.Equal(ClientPlatforms.IOS, roomRow.Platform);
    }

    private void Add(string? userId, string type, string? session, int minutesAgo, string destination = "Tòa B9",
        double? distance = null)
    {
        var log = new NavigationLog
        {
            Id = Guid.NewGuid().ToString(), UserId = userId, EventType = type, SessionId = session,
            DestinationName = destination, CreatedAt = Now.AddMinutes(-minutesAgo), DistanceMeters = distance
        };
        bed.NavigationLogs.Items[log.Id] = log;
    }

    [Fact]
    public async Task Route_history_merges_each_session_and_newest_comes_first()
    {
        var user = bed.AddUser("sv@hcmut.edu.vn");
        var id = user.id!;
        Add(id, NavigationEventTypes.NavigationStart, "s1", 60, "B9", distance: 150);
        Add(id, NavigationEventTypes.NavigationArrive, "s1", 55, "B9", distance: 152.4);
        Add(id, NavigationEventTypes.NavigationStart, "s2", 40, "A4");
        Add(id, NavigationEventTypes.NavigationCancel, "s2", 38, "A4");
        Add(id, NavigationEventTypes.NavigationStart, "s3", 20, "H6");
        Add(id, NavigationEventTypes.NavigationStart, null, 10, "C4");
        Add(id, NavigationEventTypes.NavigationArrive, "orphan", 5);
        Add(id, NavigationEventTypes.Search, "s4", 3);
        Add("someone-else", NavigationEventTypes.NavigationStart, "s9", 1);

        var history = (await bed.NavigationLogService.GetHistoryAsync(TestBed.TokenFor(user), 20)).ToList();

        Assert.Equal(new[] { "C4", "H6", "A4", "B9" }, history.Select(h => h.DestinationName));
        Assert.Equal(new[] { RouteStatuses.Started, RouteStatuses.Started, RouteStatuses.Cancelled, RouteStatuses.Arrived },
            history.Select(h => h.Status));
        Assert.Null(history[0].SessionId);
        Assert.Equal(152.4, history[3].DistanceMeters);
        Assert.Equal(Now.AddMinutes(-55).UtcDateTime, history[3].EndedAt);
        Assert.Null(history[1].EndedAt);

        Assert.Equal(2, (await bed.NavigationLogService.GetHistoryAsync(TestBed.TokenFor(user), 2)).Count());
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.GetHistoryAsync(TestBed.TokenFor(user), 101));
    }

    [Fact]
    public async Task Deleting_history_detaches_the_logs_but_keeps_them()
    {
        var user = bed.AddUser("sv@hcmut.edu.vn");
        await bed.NavigationLogService.CreateAsync(Log(), TestBed.TokenFor(user), null);
        await bed.NavigationLogService.CreateAsync(Log(NavigationEventTypes.NavigationArrive), TestBed.TokenFor(user), null);
        await bed.NavigationLogService.CreateAsync(Log(), null, GuestId);

        Assert.True(await bed.NavigationLogService.ClearHistoryAsync(TestBed.TokenFor(user)));

        Assert.Empty(await bed.NavigationLogService.GetHistoryAsync(TestBed.TokenFor(user), 20));
        Assert.Equal(3, bed.NavigationLogs.Items.Count);
        Assert.All(bed.NavigationLogs.Items.Values, log => Assert.Null(log.UserId));
        Assert.Single(bed.NavigationLogs.Items.Values, log => log.GuestId == GuestId);
    }

    [Fact]
    public async Task Admin_log_list_names_users_and_buildings()
    {
        var user = bed.AddUser("sv@hcmut.edu.vn");
        await bed.NavigationLogService.CreateAsync(Log(), TestBed.TokenFor(user), null);
        await bed.NavigationLogService.CreateAsync(Log(NavigationEventTypes.Search), null, GuestId);
        bed.Time.Advance(TimeSpan.FromMinutes(1)); // "to" defaults to now and is exclusive

        var page = await bed.NavigationLogService.GetLogsForAdminAsync(AdminToken(), 1, 20, null, null, null, null, null);
        Assert.Equal(2, page.TotalItems);
        var signedIn = page.Items.Single(l => !l.IsGuest);
        Assert.Equal("sv@hcmut.edu.vn", signedIn.UserEmail);
        Assert.Equal("B9", signedIn.BuildingName);
        Assert.Single((await bed.NavigationLogService.GetLogsForAdminAsync(AdminToken(), 1, 20, null, "Search", null, null, null)).Items);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => bed.NavigationLogService.GetLogsForAdminAsync(
            TestBed.TokenFor(Employee()), 1, 20, null, null, null, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.NavigationLogService.GetLogsForAdminAsync(
            AdminToken(), 1, 101, null, null, null, null, null));
    }
}

public class NavigationStatisticsTests : GapFeatureTestBase
{
    // The test clock is 2026-11-22 08:00 UTC = 15:00 in Vietnam.
    private void Add(string type, string? building, string destination, DateTimeOffset at, string? userId = null,
        string? guestId = null, string? query = null, string platform = "Android")
    {
        var log = new NavigationLog
        {
            Id = Guid.NewGuid().ToString(), EventType = type, BuildingId = building, DestinationName = destination,
            CreatedAt = at, UserId = userId, GuestId = guestId, Query = query, Platform = platform
        };
        bed.NavigationLogs.Items[log.Id] = log;
    }

    [Fact]
    public async Task Statistics_aggregate_totals_destinations_queries_days_and_hours()
    {
        var day = new DateTimeOffset(2026, 11, 20, 1, 30, 0, TimeSpan.Zero); // 08:30 in Vietnam
        for (var i = 0; i < 4; i++)
            Add(NavigationEventTypes.NavigationStart, "b9", "Tòa B9", day, userId: "u1");
        for (var i = 0; i < 3; i++)
            Add(NavigationEventTypes.NavigationArrive, "b9", "Tòa B9", day.AddMinutes(10), userId: "u1");
        Add(NavigationEventTypes.NavigationCancel, "b9", "Tòa B9", day.AddMinutes(11), userId: "u2");
        Add(NavigationEventTypes.NavigationStart, "a4", "A4", day, guestId: "g1", platform: "iOS");
        Add(NavigationEventTypes.Search, "a4", "A4", day, guestId: "g1", query: " B9 ", platform: "iOS");
        Add(NavigationEventTypes.Search, "a4", "A4", day, guestId: "g2", query: "b9");
        Add(NavigationEventTypes.Search, null, "Căn tin", day, guestId: "g2", query: "Căn tin");
        Add(NavigationEventTypes.Search, null, "căn tin ", day, query: "an uong");
        // 23:30 UTC on the 20th is 06:30 on the 21st in Vietnam.
        Add(NavigationEventTypes.NavigationStart, null, "Căn tin", new DateTimeOffset(2026, 11, 20, 23, 30, 0, TimeSpan.Zero), userId: "u2");
        Add(NavigationEventTypes.NavigationStart, "b9", "Tòa B9", new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero));

        var stats = await bed.Statistics.GetAsync(TestBed.TokenFor(Employee()), "2026-11-19", "2026-11-22", null, null, null);

        Assert.Equal(4, stats.TotalSearches);
        Assert.Equal(6, stats.TotalNavigations);
        Assert.Equal(3, stats.TotalArrivals);
        Assert.Equal(1, stats.TotalCancellations);
        Assert.Equal(0.5, stats.ArrivalRate);
        Assert.Equal(2, stats.UniqueUsers);
        Assert.Equal(2, stats.GuestSessions);

        // A known building is named as it is now, not as the app logged it.
        Assert.Equal(new[] { "B9", "A4", "Căn tin" }, stats.TopDestinations.Select(d => d.DestinationName));
        var b9 = stats.TopDestinations[0];
        Assert.Equal(("b9", 0, 4, 3), (b9.BuildingId, b9.Searches, b9.Navigations, b9.Arrivals));
        Assert.Equal((1, 2), (stats.TopDestinations[2].Navigations, stats.TopDestinations[2].Searches));

        Assert.Equal(new[] { "b9", "an uong", "căn tin" }, stats.TopQueries.Select(q => q.Query));
        Assert.Equal(2, stats.TopQueries[0].Count);

        Assert.Equal(new[] { "2026-11-19", "2026-11-20", "2026-11-21", "2026-11-22" }, stats.ByDay.Select(d => d.Date));
        Assert.Equal(new[] { 0, 5, 1, 0 }, stats.ByDay.Select(d => d.Navigations));
        Assert.Equal(new[] { 0, 4, 0, 0 }, stats.ByDay.Select(d => d.Searches));
        Assert.Equal(24, stats.ByHour.Count);
        Assert.Equal(5, stats.ByHour[8].Count);
        Assert.Equal(1, stats.ByHour[6].Count);
        Assert.Equal(6, stats.ByHour.Sum(h => h.Count));
        Assert.Equal("Android", stats.ByPlatform[0].Platform);
        Assert.Equal(2, stats.ByPlatform.Single(p => p.Platform == "iOS").Count);
    }

    [Fact]
    public async Task Statistics_filter_by_campus_and_handle_an_empty_period()
    {
        var at = Now.AddHours(-1);
        Add(NavigationEventTypes.NavigationStart, "b9", "B9", at);
        Add(NavigationEventTypes.NavigationStart, "h6", "H6", at);
        Add(NavigationEventTypes.NavigationStart, null, "Cổng", at);
        var token = AdminToken();

        var lt = await bed.Statistics.GetAsync(token, null, null, "lt", null, null);
        Assert.Equal(1, lt.TotalNavigations);
        Assert.Equal("b9", Assert.Single(lt.TopDestinations).BuildingId);
        Assert.Equal(31, lt.ByDay.Count);

        var empty = await bed.Statistics.GetAsync(token, "2026-01-01", "2026-01-03", null, null, null);
        Assert.Equal(0, empty.ArrivalRate);
        Assert.Equal(3, empty.ByDay.Count);
        Assert.All(empty.ByDay, d => Assert.Equal(0, d.Navigations));
        Assert.Empty(empty.TopDestinations);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.Statistics.GetAsync(bed.TokenFor(UserRoles.Customer), null, null, null, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.Statistics.GetAsync(token, null, null, null, null, "Nokia"));
    }
}

public class FeedbackAndErrorLogTests : GapFeatureTestBase
{
    [Fact]
    public async Task Feedback_is_validated_and_summarised()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => bed.FeedbackService.SubmitAsync(
            new FeedbackRequest { Rating = 6, Category = "App" }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.FeedbackService.SubmitAsync(
            new FeedbackRequest { Category = "App" }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.FeedbackService.SubmitAsync(
            new FeedbackRequest { Rating = 3, Category = "Food" }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.FeedbackService.SubmitAsync(
            new FeedbackRequest { Rating = 3, Category = "App", Content = new string('x', 2001) }, null, null));

        var user = bed.AddUser("sv@hcmut.edu.vn");
        await bed.FeedbackService.SubmitAsync(new FeedbackRequest { Rating = 5, Category = "navigation", BuildingId = "b9" },
            TestBed.TokenFor(user), null);
        await bed.FeedbackService.SubmitAsync(new FeedbackRequest { Rating = 4, Category = "App", BuildingId = "gone" }, null, "g");
        var third = await bed.FeedbackService.SubmitAsync(new FeedbackRequest { Rating = 4, Category = "App" }, null, null);
        bed.Time.Advance(TimeSpan.FromMinutes(1));

        var summary = await bed.FeedbackService.GetSummaryAsync(AdminToken(), null, null);
        Assert.Equal(3, summary.Total);
        Assert.Equal(4.33, summary.AverageRating);
        Assert.Equal(3, summary.NewCount);
        Assert.Equal(new[] { 0, 0, 0, 2, 1 }, summary.ByRating.Select(r => r.Count));
        Assert.Equal(2, summary.ByCategory.Single(c => c.Key == "App").Count);
        Assert.Equal(5, summary.ByCategory.Count);
        Assert.Equal(0, FeedbackService.Summarize(Array.Empty<Feedback>()).AverageRating);

        var reviewed = await bed.FeedbackService.UpdateAsync(AdminToken(), third.Id!,
            new UpdateFeedbackRequest { Status = "Resolved", AdminNote = "Đã sửa" });
        Assert.Equal(FeedbackStatuses.Resolved, reviewed.Status);
        Assert.True(reviewed.IsGuest);
        Assert.NotNull(reviewed.ReviewedAt);
        await Assert.ThrowsAsync<ArgumentException>(() => bed.FeedbackService.UpdateAsync(AdminToken(), third.Id!,
            new UpdateFeedbackRequest { Status = "Done" }));

        var page = await bed.FeedbackService.GetAsync(AdminToken(), 1, 20, null, null, 5, null, null);
        var item = Assert.Single(page.Items);
        Assert.Equal("B9", item.BuildingName);
        Assert.Equal("sv@hcmut.edu.vn", item.UserEmail);
        Assert.False(item.IsGuest);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            bed.FeedbackService.GetSummaryAsync(TestBed.TokenFor(Employee()), null, null));
    }

    [Fact]
    public async Task App_errors_are_validated_resolved_and_summarised()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => bed.ErrorLogService.ReportAsync(
            new ErrorReportRequest { Level = "Info", Message = "x" }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.ErrorLogService.ReportAsync(
            new ErrorReportRequest { Level = "Error", Message = new string('x', 1001) }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() => bed.ErrorLogService.ReportAsync(
            new ErrorReportRequest { Level = "Error", Message = "x", Context = new string('x', 201) }, null, null));

        var reported = await bed.ErrorLogService.ReportAsync(new ErrorReportRequest
        {
            Level = "fatal", Message = "NullReferenceException: x", Detail = "at Foo()", Platform = "Android", AppVersion = "1.0.3"
        }, null, "g");
        var row = bed.ErrorLogs.Items[reported.Id!];
        Assert.Equal((ErrorSources.App, ErrorLevels.Fatal, "g"), (row.Source, row.Level, row.GuestId));

        var admin = bed.AddUser("admin@hcmut.edu.vn", role: UserRoles.Admin);
        var resolved = await bed.ErrorLogService.UpdateAsync(TestBed.TokenFor(admin), reported.Id!,
            new UpdateErrorLogRequest { Resolved = true, AdminNote = "Đã sửa ở 1.0.4" });
        Assert.True(resolved.Resolved);
        Assert.Equal("Test", resolved.ResolvedByName);
        Assert.NotNull(resolved.ResolvedAt);
        var reopened = await bed.ErrorLogService.UpdateAsync(TestBed.TokenFor(admin), reported.Id!,
            new UpdateErrorLogRequest { Resolved = false });
        Assert.Null(reopened.ResolvedAt);
        Assert.Equal("Đã sửa ở 1.0.4", reopened.AdminNote);

        bed.Time.Advance(TimeSpan.FromMinutes(1));
        var summary = await bed.ErrorLogService.GetSummaryAsync(TestBed.TokenFor(admin), null, null);
        Assert.Equal((1, 1), (summary.Total, summary.Unresolved));
        Assert.Equal(1, summary.BySource.Single(s => s.Key == "App").Count);
        Assert.Equal(4, summary.BySource.Count);
        Assert.Equal(31, summary.ByDay.Count);
        Assert.Equal(1, summary.ByDay[^1].Count);
    }

    [Fact]
    public async Task Api_errors_are_recorded_without_secrets_and_never_throw()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IErrorLogRepository>(bed.ErrorLogs);
        using var provider = services.BuildServiceProvider();
        var writer = new ErrorLogWriter(provider.GetRequiredService<IServiceScopeFactory>(), bed.Time,
            NullLogger<ErrorLogWriter>.Instance);

        Exception failure;
        try
        {
            throw new InvalidCastException("token eyJhbGciOi.eyJzdWIiOi.c2lnbmF0dXJl and Bearer abc.def " + new string('x', 2000));
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        await writer.RecordApiErrorAsync(failure, "GET /api/v1/campus/map");

        var row = Assert.Single(bed.ErrorLogs.Items.Values);
        Assert.Equal(ErrorSources.Api, row.Source);
        Assert.Equal("GET /api/v1/campus/map", row.Context);
        Assert.StartsWith("InvalidCastException: token *** and Bearer ***", row.Message);
        Assert.Equal(ErrorLogService.MaxMessageLength, row.Message!.Length);
        Assert.Contains(nameof(Api_errors_are_recorded_without_secrets_and_never_throw), row.Detail);

        bed.ErrorLogs.Fail = true;
        await writer.RecordApiErrorAsync(new Exception("again"), null);
        Assert.Single(bed.ErrorLogs.Items);
    }
}

public class GuestChatTests : GapFeatureTestBase
{
    [Fact]
    public async Task Guest_chat_validates_the_message_and_answers_without_storing()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => bed.GuestChat.AskAsync(new GuestChatRequest { Message = " " }, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.GuestChat.AskAsync(new GuestChatRequest { Message = new string('x', 1001) }, null, null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            bed.GuestChat.AskAsync(new GuestChatRequest { Message = "B9 ở đâu?" }, "garbage", null));

        // No chatbot configured in tests: the service answers with its built-in notice.
        var answer = await bed.GuestChat.AskAsync(new GuestChatRequest { Message = "B9 ở đâu?" }, null, null);
        Assert.Contains("Chatbot chưa được cấu hình", answer.Reply);
    }
}
