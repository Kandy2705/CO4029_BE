using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Domain.Constants;
using CO4029_BE.Tests.Fakes;

namespace CO4029_BE.Tests;

/// <summary>Support center: question processing status/notes and category management (report 4.2.1.g).</summary>
public class SupportServiceTests
{
    private readonly TestBed bed = new();

    private string Staff(string role = UserRoles.Employee)
        => TestBed.TokenFor(bed.AddUser($"{role.ToLower()}-{Guid.NewGuid():N}@hcmut.edu.vn", role: role));

    private Category AddCategory(string name, int order = 0, bool active = true)
    {
        var category = new Category { ID = Guid.NewGuid().ToString(), Name = name, DisplayOrder = order, IsActive = active };
        bed.Categories.Items[category.ID] = category;
        return category;
    }

    private Question AddQuestion(string? categoryId = null)
    {
        var question = new Question { ID = Guid.NewGuid().ToString(), Content = "Phòng H6 ở đâu?", CategoryID = categoryId };
        bed.Questions.Items[question.ID] = question;
        return question;
    }

    [Fact]
    public async Task Category_keeps_description_order_and_active_flag()
    {
        var created = await bed.Support.CreateCategory(new CreateCategoryRequest
        {
            Name = "  Học vụ  ", Description = "Đăng ký môn, điểm", DisplayOrder = 2, IsActive = false
        }, Staff());

        Assert.Equal("Học vụ", created.Name);
        Assert.Equal("Đăng ký môn, điểm", created.Description);
        Assert.Equal(2, created.DisplayOrder);
        Assert.False(created.IsActive);
    }

    [Fact]
    public async Task New_category_is_active_with_order_zero_by_default()
    {
        var created = await bed.Support.CreateCategory(new CreateCategoryRequest { Name = "Khác" }, Staff());
        Assert.True(created.IsActive);
        Assert.Equal(0, created.DisplayOrder);
        Assert.Null(created.Description);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Category_name_is_required(string name)
        => await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Support.CreateCategory(new CreateCategoryRequest { Name = name }, Staff()));

    [Fact]
    public async Task Negative_display_order_is_rejected()
        => await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Support.CreateCategory(new CreateCategoryRequest { Name = "A", DisplayOrder = -1 }, Staff()));

    [Fact]
    public async Task Categories_are_listed_by_display_order_then_name()
    {
        AddCategory("Ký túc xá", order: 2);
        AddCategory("Thư viện", order: 1);
        AddCategory("Học phí", order: 1);

        var names = (await bed.Support.GetCategories(Staff())).Select(c => c.Name).ToList();
        Assert.Equal(new[] { "Học phí", "Thư viện", "Ký túc xá" }, names);
    }

    [Fact]
    public async Task Update_changes_only_the_fields_that_were_sent()
    {
        var category = AddCategory("Học vụ", order: 3);
        category.Description = "Cũ";

        var updated = await bed.Support.UpdateCategory(new CreateCategoryRequest { IsActive = false }, category.ID!, Staff());

        Assert.Equal("Học vụ", updated.Name);
        Assert.Equal("Cũ", updated.Description);
        Assert.Equal(3, updated.DisplayOrder);
        Assert.False(updated.IsActive);
    }

    [Fact]
    public async Task Several_unused_categories_are_deleted_together()
    {
        var a = AddCategory("A");
        var b = AddCategory("B");
        var kept = AddCategory("C");

        var deleted = await bed.Support.DeleteCategories(new DeleteCategoriesRequest { Ids = new() { a.ID!, b.ID!, a.ID! } }, Staff());

        Assert.Equal(2, deleted);
        Assert.Equal(new[] { kept.ID }, bed.Categories.Items.Keys.ToArray());
    }

    [Fact]
    public async Task Nothing_is_deleted_when_one_category_is_still_used()
    {
        var free = AddCategory("Trống");
        var used = AddCategory("Đang dùng");
        AddQuestion(used.ID);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.Support.DeleteCategories(new DeleteCategoriesRequest { Ids = new() { free.ID!, used.ID! } }, Staff()));

        Assert.Contains("Đang dùng (1 câu hỏi)", error.Message);
        Assert.Equal(2, bed.Categories.Items.Count);
    }

    [Fact]
    public async Task Deleting_an_unknown_category_is_not_found_and_deletes_nothing()
    {
        var a = AddCategory("A");
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            bed.Support.DeleteCategories(new DeleteCategoriesRequest { Ids = new() { a.ID!, "missing" } }, Staff()));
        Assert.Single(bed.Categories.Items);
    }

    [Fact]
    public async Task Empty_delete_request_is_rejected()
        => await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Support.DeleteCategories(new DeleteCategoriesRequest { Ids = new() }, Staff()));

    [Fact]
    public async Task Single_delete_refuses_a_category_in_use()
    {
        var used = AddCategory("Học vụ");
        AddQuestion(used.ID);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bed.Support.DeleteCategory(used.ID!, Staff()));
        Assert.Single(bed.Categories.Items);
    }

    [Fact]
    public async Task Customers_cannot_manage_categories()
        => await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            bed.Support.CreateCategory(new CreateCategoryRequest { Name = "A" }, Staff(UserRoles.Customer)));

    [Fact]
    public async Task New_question_starts_as_pending()
    {
        var category = AddCategory("Học vụ");
        var created = await bed.Support.CreateQuestion(
            new CreateQuestionRequest { Content = "Hỏi", CategoryId = category.ID }, Staff(UserRoles.Customer));
        Assert.Equal(QuestionStatuses.Pending, created.Status);
    }

    [Fact]
    public async Task Inactive_category_cannot_receive_new_questions()
    {
        var closed = AddCategory("Cũ", active: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bed.Support.CreateQuestion(new CreateQuestionRequest { Content = "Hỏi", CategoryId = closed.ID }, Staff(UserRoles.Customer)));
    }

    [Fact]
    public async Task Staff_update_status_and_note()
    {
        var question = AddQuestion();

        var updated = await bed.Support.UpdateQuestionStatus(question.ID!,
            new UpdateQuestionStatusRequest { Status = QuestionStatuses.InProgress, Note = "  Chờ phòng Đào tạo  " }, Staff());

        Assert.Equal(QuestionStatuses.InProgress, updated.Status);
        Assert.Equal("Chờ phòng Đào tạo", updated.Note);
        Assert.Equal(QuestionStatuses.InProgress, bed.Questions.Items[question.ID!].Status);
    }

    [Fact]
    public async Task Omitted_note_is_kept_and_empty_note_is_cleared()
    {
        var question = AddQuestion();
        question.Note = "Ghi chú cũ";

        await bed.Support.UpdateQuestionStatus(question.ID!, new UpdateQuestionStatusRequest { Status = QuestionStatuses.Resolved }, Staff());
        Assert.Equal("Ghi chú cũ", question.Note);

        await bed.Support.UpdateQuestionStatus(question.ID!, new UpdateQuestionStatusRequest { Status = QuestionStatuses.Resolved, Note = "" }, Staff());
        Assert.Null(question.Note);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Done")]
    [InlineData("resolved")]
    public async Task Unknown_status_is_rejected(string? status)
        => await Assert.ThrowsAsync<ArgumentException>(() =>
            bed.Support.UpdateQuestionStatus(AddQuestion().ID!, new UpdateQuestionStatusRequest { Status = status }, Staff()));

    [Fact]
    public async Task Customers_cannot_change_the_status()
        => await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            bed.Support.UpdateQuestionStatus(AddQuestion().ID!,
                new UpdateQuestionStatusRequest { Status = QuestionStatuses.Resolved }, Staff(UserRoles.Customer)));
}
