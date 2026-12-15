using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.Application.Services;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Tests.Fakes;

namespace CO4029_BE.Tests;

public class CampusSiteServiceTests
{
    private readonly TestBed bed = new();
    private readonly InMemoryCampusRepository campuses = new();
    private readonly InMemoryBuildingRepository buildings = new();

    private CampusSiteService Service => new(campuses, buildings, bed.CurrentUser);
    private string Employee => TestBed.TokenFor(bed.AddUser(Guid.NewGuid() + "@hcmut.edu.vn", role: UserRoles.Employee));

    private static CampusRequest Valid(string name = "Dĩ An") =>
        new() { Name = name, OriginLatitude = 10.88, OriginLongitude = 106.80 };

    [Fact]
    public async Task Create_applies_defaults_and_trims()
    {
        var created = await Service.CreateCampus(new CampusRequest
        {
            Name = "  Dĩ An ", Address = "  ", OriginLatitude = 10.88, OriginLongitude = 106.80
        }, Employee);

        Assert.Equal("Dĩ An", created.Name);
        Assert.Null(created.Address);
        Assert.Equal(0, created.OriginAltitude);
        Assert.Equal(1000, created.RadiusMeters);
        Assert.Equal(0, created.BuildingCount);
        Assert.False(string.IsNullOrEmpty(created.Id));
    }

    public static TheoryData<CampusRequest> InvalidRequests => new()
    {
        new CampusRequest { Name = " ", OriginLatitude = 10, OriginLongitude = 106 },
        new CampusRequest { Name = "X", OriginLatitude = 90.1, OriginLongitude = 106 },
        new CampusRequest { Name = "X", OriginLatitude = -91, OriginLongitude = 106 },
        new CampusRequest { Name = "X", OriginLatitude = 10, OriginLongitude = 180.5 },
        new CampusRequest { Name = "X", OriginLatitude = 10, OriginLongitude = -181 },
        new CampusRequest { Name = "X", OriginLatitude = 10, OriginLongitude = 106, RadiusMeters = 0 },
        new CampusRequest { Name = "X", OriginLatitude = 10, OriginLongitude = 106, RadiusMeters = -5 },
        new CampusRequest { Name = "X", OriginLongitude = 106 },
        new CampusRequest { Name = "X", OriginLatitude = double.NaN, OriginLongitude = 106 },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task Invalid_campus_is_rejected(CampusRequest request)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Service.CreateCampus(request, Employee));
        Assert.Empty(campuses.Items);
    }

    [Fact]
    public async Task Update_keeps_missing_fields_and_validates_the_result()
    {
        var token = Employee;
        var created = await Service.CreateCampus(Valid(), token);

        var updated = await Service.UpdateCampus(created.Id!, new CampusRequest { RadiusMeters = 2500, OriginAltitude = 5 }, token);
        Assert.Equal("Dĩ An", updated.Name);
        Assert.Equal(10.88, updated.OriginLatitude);
        Assert.Equal(2500, updated.RadiusMeters);
        Assert.Equal(5, campuses.Items[created.Id!].OriginAltitude);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service.UpdateCampus(created.Id!, new CampusRequest { OriginLatitude = 100 }, token));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.UpdateCampus("missing", Valid(), token));
    }

    [Fact]
    public async Task Duplicate_name_is_a_conflict()
    {
        var token = Employee;
        await Service.CreateCampus(Valid("Lý Thường Kiệt"), token);
        var other = await Service.CreateCampus(Valid("Dĩ An"), token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service.CreateCampus(Valid("lý thường kiệt"), token));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Service.UpdateCampus(other.Id!, new CampusRequest { Name = "Lý Thường Kiệt" }, token));
        // Renaming a campus to its own name is fine.
        await Service.UpdateCampus(other.Id!, new CampusRequest { Name = "Dĩ An" }, token);
    }

    [Fact]
    public async Task Delete_is_a_conflict_while_buildings_reference_the_campus()
    {
        var token = Employee;
        var campus = await Service.CreateCampus(Valid(), token);
        await buildings.CreateAsync(new Building { ID = "b1", Name = "B1", CampusId = campus.Id });

        Assert.Equal(1, (await Service.GetCampus(campus.Id!, token)).BuildingCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service.DeleteCampus(campus.Id!, token));
        Assert.True(campuses.Items.ContainsKey(campus.Id!));

        await buildings.DeleteAsync("b1");
        Assert.True(await Service.DeleteCampus(campus.Id!, token));
        Assert.Empty(campuses.Items);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.DeleteCampus(campus.Id!, token));
    }

    [Fact]
    public async Task List_is_sorted_with_building_counts()
    {
        var token = Employee;
        var b = await Service.CreateCampus(Valid("B site"), token);
        await Service.CreateCampus(Valid("A site"), token);
        await buildings.CreateAsync(new Building { Name = "x", CampusId = b.Id });
        await buildings.CreateAsync(new Building { Name = "y", CampusId = b.Id });
        await buildings.CreateAsync(new Building { Name = "z" });

        var list = (await Service.GetCampuses(token)).ToList();
        Assert.Equal(new[] { "A site", "B site" }, list.Select(c => c.Name));
        Assert.Equal(new[] { 0, 2 }, list.Select(c => c.BuildingCount));
    }

    [Fact]
    public async Task Customers_cannot_manage_campuses()
    {
        var customer = TestBed.TokenFor(bed.AddUser("sv@hcmut.edu.vn"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service.GetCampuses(customer));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service.CreateCampus(Valid(), customer));
        Assert.Empty(campuses.Items);
    }
}

public class BuildingEntranceServiceTests
{
    private readonly TestBed bed = new();
    private readonly InMemoryBuildingEntranceRepository entrances = new();
    private readonly InMemoryBuildingRepository buildings = new();

    private BuildingEntranceService Service => new(entrances, buildings, bed.CurrentUser,
        new AreaAccessService(bed.AreaAssignments, buildings));
    private readonly string token;

    public BuildingEntranceServiceTests()
    {
        token = TestBed.TokenFor(bed.AddUser("staff@hcmut.edu.vn", role: UserRoles.Admin));
        buildings.Items["b1"] = new Building { ID = "b1", Name = "B1" };
        buildings.Items["b2"] = new Building { ID = "b2", Name = "B2" };
    }

    private static EntranceRequest Gate(string name, bool? primary = null, int? order = null) =>
        new() { Name = name, Latitude = 10.77, Longitude = 106.65, IsPrimary = primary, SortOrder = order };

    private List<string?> Primaries(string buildingId) =>
        entrances.Items.Values.Where(e => e.BuildingId == buildingId && e.IsPrimary).Select(e => e.Name).ToList();

    [Fact]
    public async Task First_entrance_becomes_primary_automatically()
    {
        var first = await Service.CreateEntrance("b1", Gate("Cổng 1", primary: false), token);
        var second = await Service.CreateEntrance("b1", Gate("Cổng 2"), token);

        Assert.True(first.IsPrimary);
        Assert.False(second.IsPrimary);
        Assert.Equal("b1", first.BuildingId);
        Assert.Equal(new[] { "Cổng 1" }, Primaries("b1"));
    }

    [Fact]
    public async Task Marking_one_primary_clears_the_others_of_the_same_building_only()
    {
        await Service.CreateEntrance("b1", Gate("Cổng 1"), token);
        await Service.CreateEntrance("b2", Gate("Other"), token);
        var second = await Service.CreateEntrance("b1", Gate("Cổng 2", primary: true), token);
        Assert.Equal(new[] { "Cổng 2" }, Primaries("b1"));

        var third = await Service.CreateEntrance("b1", Gate("Cổng 3"), token);
        var updated = await Service.UpdateEntrance(third.Id!, new EntranceRequest { IsPrimary = true }, token);
        Assert.True(updated.IsPrimary);
        Assert.Equal("Cổng 3", updated.Name);
        Assert.Equal(new[] { "Cổng 3" }, Primaries("b1"));
        Assert.Equal(new[] { "Other" }, Primaries("b2"));
        Assert.False(entrances.Items[second.Id!].IsPrimary);
    }

    [Fact]
    public async Task Deleting_the_primary_promotes_the_next_entrance()
    {
        var main = await Service.CreateEntrance("b1", Gate("Cổng chính"), token);
        await Service.CreateEntrance("b1", Gate("Cổng B", order: 2), token);
        await Service.CreateEntrance("b1", Gate("Cổng A", order: 1), token);

        await Service.DeleteEntrance(main.Id!, token);

        Assert.Equal(new[] { "Cổng A" }, Primaries("b1"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.DeleteEntrance(main.Id!, token));
    }

    [Fact]
    public async Task Entrances_are_ordered_by_sort_order_then_name()
    {
        await Service.CreateEntrance("b1", Gate("Zeta", order: 0), token);
        await Service.CreateEntrance("b1", Gate("beta", order: 1), token);
        await Service.CreateEntrance("b1", Gate("Alpha", order: 1), token);
        await Service.CreateEntrance("b1", Gate("Gamma", order: -1), token);

        var list = await Service.GetEntrances("b1", token);
        Assert.Equal(new[] { "Gamma", "Zeta", "Alpha", "beta" }, list.Select(e => e.Name));
        Assert.Empty(await Service.GetEntrances("b2", token));
    }

    [Fact]
    public async Task Invalid_entrances_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Service.CreateEntrance("b1",
            new EntranceRequest { Name = "x", Latitude = 91, Longitude = 106 }, token));
        await Assert.ThrowsAsync<ArgumentException>(() => Service.CreateEntrance("b1",
            new EntranceRequest { Name = "x", Latitude = 10, Longitude = -180.01 }, token));
        await Assert.ThrowsAsync<ArgumentException>(() => Service.CreateEntrance("b1",
            new EntranceRequest { Name = "x", Longitude = 106 }, token));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.CreateEntrance("missing", Gate("x"), token));
        Assert.Empty(entrances.Items);

        var gate = await Service.CreateEntrance("b1", Gate("x"), token);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service.UpdateEntrance(gate.Id!, new EntranceRequest { Latitude = -95 }, token));
        Assert.Equal(10.77, entrances.Items[gate.Id!].Latitude);
    }

    [Fact]
    public async Task Customers_cannot_manage_entrances()
    {
        var customer = TestBed.TokenFor(bed.AddUser("sv@hcmut.edu.vn"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service.GetEntrances("b1", customer));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service.CreateEntrance("b1", Gate("x"), customer));
    }
}

public class BuildingCampusTests
{
    private readonly TestBed bed = new();
    private readonly InMemoryBuildingRepository buildings = new();
    private readonly InMemoryCampusRepository campuses = new();
    private readonly string token;

    private CampusService Service => new(buildings, campuses, bed.CurrentUser,
        new ChangeRequestService(bed.ChangeRequests, buildings, campuses, bed.Users, bed.CurrentUser,
            new AreaAccessService(bed.AreaAssignments, buildings), bed.Time));

    public BuildingCampusTests()
    {
        // Admin: Employee building writes go through change requests (ChangeRequestTests).
        token = TestBed.TokenFor(bed.AddUser("staff@hcmut.edu.vn", role: UserRoles.Admin));
        campuses.Items["lt"] = new Campus { Id = "lt", Name = "Cơ sở Lý Thường Kiệt", OriginLatitude = 10.77, OriginLongitude = 106.65 };
        campuses.Items["da"] = new Campus { Id = "da", Name = "Cơ sở Dĩ An", OriginLatitude = 10.88, OriginLongitude = 106.80 };
    }

    [Fact]
    public async Task Create_and_update_link_buildings_to_existing_campuses()
    {
        var created = (await Service.CreateBuilding(new CreateBuildingRequest { Name = "B1", CampusId = "lt" }, token)).Building!;
        Assert.Equal("lt", created.CampusId);
        Assert.Equal("Cơ sở Lý Thường Kiệt", created.CampusName);

        var kept = (await Service.UpdateBuilding(new UpdateBuildingRequest { Name = "B1 mới" }, token, created.Id!)).Building!;
        Assert.Equal("lt", kept.CampusId);

        var moved = (await Service.UpdateBuilding(new UpdateBuildingRequest { CampusId = "da" }, token, created.Id!)).Building!;
        Assert.Equal("Cơ sở Dĩ An", moved.CampusName);
        Assert.Equal("da", buildings.Items[created.Id!].CampusId);

        var detached = (await Service.UpdateBuilding(new UpdateBuildingRequest { CampusId = "" }, token, created.Id!)).Building!;
        Assert.Null(detached.CampusId);
        Assert.Null(detached.CampusName);

        var list = (await Service.GetAllBuildings(token)).ToList();
        Assert.Single(list);
    }

    [Fact]
    public async Task Unknown_campus_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service.CreateBuilding(new CreateBuildingRequest { Name = "B1", CampusId = "nowhere" }, token));
        Assert.Empty(buildings.Items);

        var created = (await Service.CreateBuilding(new CreateBuildingRequest { Name = "B1" }, token)).Building!;
        Assert.Null(created.CampusId);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service.UpdateBuilding(new UpdateBuildingRequest { CampusId = "nowhere" }, token, created.Id!));
    }

    [Fact]
    public async Task Building_list_carries_campus_names()
    {
        await buildings.CreateAsync(new Building { ID = "b1", Name = "B1", CampusId = "lt" });
        await buildings.CreateAsync(new Building { ID = "b2", Name = "B2" });

        var list = (await Service.GetAllBuildings(token)).ToDictionary(b => b.Id!);
        Assert.Equal("Cơ sở Lý Thường Kiệt", list["b1"].CampusName);
        Assert.Null(list["b2"].CampusName);
        Assert.Equal("lt", (await Service.GetBuildingById("b1", token)).CampusId);
    }
}
