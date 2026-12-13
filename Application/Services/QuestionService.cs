using CO4029_BE.Application.Abstractions;
using CO4029_BE.Infrastructure.Repository;
using CO4029_BE.API.Contracts.Mappers;
using CO4029_BE.API.Contracts.Requests;
using CO4029_BE.API.Contracts.Responses;
using CO4029_BE.Domain.Entities;
using CO4029_BE.Utils;

namespace CO4029_BE.Application.Services;

public class QuestionService
{
    private readonly IQuestionRepository _questionRepository;
    private readonly IAnswerRepository _answerRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserResolver _currentUser;

    public QuestionService(IQuestionRepository questionRepository
        , IAnswerRepository answerRepository
        , ICategoryRepository categoryRepository
        , IUserRepository userRepository
        , ICurrentUserResolver currentUser)
    {
        _questionRepository = questionRepository;
        _answerRepository = answerRepository;
        _categoryRepository = categoryRepository;
        _userRepository = userRepository;
        _currentUser = currentUser;
    }

    public async Task<CategoryReponse> CreateCategory(CreateCategoryRequest categoryRequest, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        if (string.IsNullOrWhiteSpace(categoryRequest.Name))
            throw new ArgumentException("Tên danh mục là bắt buộc.");
        ValidateDisplayOrder(categoryRequest.DisplayOrder);

        Category category = new Category
        {
            Name = categoryRequest.Name.Trim(),
            Description = EmptyToNull(categoryRequest.Description),
            DisplayOrder = categoryRequest.DisplayOrder ?? 0,
            IsActive = categoryRequest.IsActive ?? true,
        };
        var reponse = await _categoryRepository.CreateAsync(category);
        return reponse.ToReponse();
    }

    public async Task<IEnumerable<CategoryReponse>> GetCategories(string accessToken)
    {
        var  user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var reponse = await _categoryRepository.GetAllAsync();
        return reponse
            .OrderBy(category => category.DisplayOrder)
            .ThenBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(category => category.ToReponse());
    }

    public async Task<CategoryReponse> GetCategory(string categoryId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        var reponse = await _categoryRepository.GetByIdAsync(categoryId);
        if (reponse == null)
            throw new KeyNotFoundException("Không tìm thấy danh mục này");
        return reponse.ToReponse();
    }

    public async Task<CategoryReponse> UpdateCategory(CreateCategoryRequest categoryRequest
                                                    , string categoryId
                                                    , string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var existingCategory = await _categoryRepository.GetByIdAsync(categoryId);
        if (existingCategory == null)
        {
            throw new KeyNotFoundException("Không tìm thấy danh mục này");
        }
        ValidateDisplayOrder(categoryRequest.DisplayOrder);
        if (!string.IsNullOrWhiteSpace(categoryRequest.Name))
        {
            existingCategory.Name = categoryRequest.Name.Trim();
        }
        if (categoryRequest.Description != null) existingCategory.Description = EmptyToNull(categoryRequest.Description);
        if (categoryRequest.DisplayOrder.HasValue) existingCategory.DisplayOrder = categoryRequest.DisplayOrder.Value;
        if (categoryRequest.IsActive.HasValue) existingCategory.IsActive = categoryRequest.IsActive.Value;
        await _categoryRepository.UpdateAsync(categoryId, existingCategory);
        return existingCategory.ToReponse();
    }

    public async Task<bool> DeleteCategory(string categoryId, string accessToken)
    {
        await DeleteCategories(new DeleteCategoriesRequest { Ids = new List<string> { categoryId } }, accessToken);
        return true;
    }

    /// <summary>
    /// Deletes one or more categories. Every id must exist and no question may still use it;
    /// otherwise nothing is deleted (404 / 409), so the admin never ends up with a half-done delete.
    /// </summary>
    public async Task<int> DeleteCategories(DeleteCategoriesRequest request, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var ids = (request.Ids ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();
        if (ids.Count == 0)
            throw new ArgumentException("Cần chọn ít nhất một danh mục để xóa.");

        var categories = new List<Category>();
        foreach (var id in ids)
        {
            var category = await _categoryRepository.GetByIdAsync(id);
            if (category == null)
                throw new KeyNotFoundException($"Không tìm thấy danh mục với ID: {id}");
            categories.Add(category);
        }

        var inUse = new List<string>();
        foreach (var category in categories)
        {
            var count = (await _questionRepository.GetQuestionsByCategory(category.ID!)).Count();
            if (count > 0) inUse.Add($"{category.Name} ({count} câu hỏi)");
        }
        if (inUse.Count > 0)
            throw new InvalidOperationException(
                "Không thể xóa vì danh mục đang được câu hỏi sử dụng: " + string.Join(", ", inUse) + ".");

        foreach (var category in categories)
            await _categoryRepository.DeleteAsync(category.ID!);
        return categories.Count;
    }

    public async Task<QuestionReponse> CreateQuestion(CreateQuestionRequest questionRequest
                                                    , string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!string.IsNullOrWhiteSpace(questionRequest.CategoryId))
        {
            var category = await _categoryRepository.GetByIdAsync(questionRequest.CategoryId);
            if (category == null)
                throw new KeyNotFoundException("Không tìm thấy danh mục này");
            if (!category.IsActive)
                throw new InvalidOperationException("Danh mục này đã ngừng sử dụng, hãy chọn danh mục khác.");
        }

        Question newQuestion = new Question
        {
            Content = questionRequest.Content,
            Email = questionRequest.Email,
            Name = questionRequest.Name,
            CreateDate = questionRequest.CreateDate,
            CategoryID = questionRequest.CategoryId,
            UserID = user.id,
            Status = QuestionStatuses.Pending
        };
        var reponse =  await _questionRepository.CreateAsync(newQuestion);
        return reponse.ToReponse();
    }

    public async Task<IEnumerable<QuestionReponse>> GetQuestions(string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var reponse = await _questionRepository.GetAllAsync();
        return reponse.Select(question => question.ToReponse());
    }

    public async Task<QuestionReponse> GetQuestion(string questionId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var reponse = await _questionRepository.GetByIdAsync(questionId);
        if (reponse == null)
            throw new KeyNotFoundException($"Không tìm thấy câu hỏi với ID: {questionId}");
        return reponse.ToReponse();
    }

    public async Task<IEnumerable<QuestionReponse>> GetQuestionsByCategory(string categoryId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        var reponse = await _questionRepository.GetQuestionsByCategory(categoryId);
        return reponse.Select(question => question.ToReponse());
    }

    public async Task<QuestionReponse> UpdateQuestion(CreateQuestionRequest questionRequest
        , string questionId
        , string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var existingQuestion = await _questionRepository.GetByIdAsync(questionId);
        if (existingQuestion == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu hỏi với ID: {questionId}");
        }
        if (!string.IsNullOrWhiteSpace(questionRequest.Content)) existingQuestion.Content = questionRequest.Content;
        if (!string.IsNullOrWhiteSpace(questionRequest.Email))   existingQuestion.Email = questionRequest.Email;
        if (!string.IsNullOrWhiteSpace(questionRequest.Name))    existingQuestion.Name = questionRequest.Name;
        if (!string.IsNullOrWhiteSpace(questionRequest.CategoryId)) existingQuestion.CategoryID = questionRequest.CategoryId;
        if (!string.IsNullOrWhiteSpace(questionRequest.UserId))     existingQuestion.UserID = questionRequest.UserId;
    
        if (questionRequest.CreateDate.HasValue) 
        {
            existingQuestion.CreateDate = questionRequest.CreateDate.Value;
        }
        await _questionRepository.UpdateAsync(questionId, existingQuestion);
    
        return existingQuestion.ToReponse();
    }

    /// <summary>Support staff record how far a question has been handled, plus an internal note.</summary>
    public async Task<QuestionReponse> UpdateQuestionStatus(string questionId
        , UpdateQuestionStatusRequest request
        , string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        if (!QuestionStatuses.IsValid(request.Status))
            throw new ArgumentException("Trạng thái không hợp lệ. Giá trị hợp lệ: " + string.Join(", ", QuestionStatuses.All) + ".");
        if (request.Note is { Length: > 2000 })
            throw new ArgumentException("Ghi chú tối đa 2000 ký tự.");

        var existingQuestion = await _questionRepository.GetByIdAsync(questionId);
        if (existingQuestion == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu hỏi với ID: {questionId}");
        }
        existingQuestion.Status = request.Status!;
        if (request.Note != null) existingQuestion.Note = EmptyToNull(request.Note);
        await _questionRepository.UpdateAsync(questionId, existingQuestion);
        return existingQuestion.ToReponse();
    }

    public async Task<bool> DeleteQuestion(string questionId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var existingQuestion = await _questionRepository.GetByIdAsync(questionId);
        if (existingQuestion == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu hỏi với ID: {questionId}");
        }
        await _questionRepository.DeleteAsync(questionId);
        return true;
    }

    public async Task<AnswerReponse> CreateAnswer(CreateAnswerRequest answerRequest, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        Answer newAnswer = new Answer
        {
            Content = answerRequest.Content,
            CreateDate = answerRequest.CreatedDate,
            QuestionID = answerRequest.QuestionId,
            UserID = user.id
        };
        var reponse =  await _answerRepository.CreateAsync(newAnswer);
        return reponse.ToReponse();
    }

    public async Task<IEnumerable<AnswerReponse>> GetAnswers(string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var reponse = await _answerRepository.GetAllAsync();
        return reponse.Select(answer => answer.ToReponse());
    }

    public async Task<AnswerReponse> GetAnswer(string answerId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var reponse = await _answerRepository.GetByIdAsync(answerId);
        if (reponse == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu trả lời với ID: {answerId}");
        }
        return reponse.ToReponse();
    }

    public async Task<IEnumerable<AnswerReponse>> GetAnswersByUser(string userId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        
        var checkUser =  await _userRepository.GetByIdAsync(userId);
        if (checkUser == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy người dùng với ID: {userId}");
        }
        var reponse = await _answerRepository.GetAnswersByUser(userId);
        return reponse.Select(answer => answer.ToReponse());
    }

    public async Task<IEnumerable<AnswerReponse>> GetAnswersByQuestion(
        string questionId,
        string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }

        var question = await _questionRepository.GetByIdAsync(questionId);
        if (question == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu hỏi với ID: {questionId}");
        }

        var response = await _answerRepository.GetAnswersByQuestion(questionId);
        return response.Select(answer => answer.ToReponse());
    }

    public async Task<AnswerReponse> UpdateAnswer(CreateAnswerRequest answerRequest, string answerId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var existingAnswer = await  _answerRepository.GetByIdAsync(answerId);
        if (existingAnswer == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu trả lời với ID: {answerId}");
        }
        
        if (!string.IsNullOrWhiteSpace(answerRequest.Content)) existingAnswer.Content = answerRequest.Content;
        if (!string.IsNullOrWhiteSpace(answerRequest.UserId))   existingAnswer.UserID = answerRequest.UserId;
        if (!string.IsNullOrWhiteSpace(answerRequest.QuestionId))    existingAnswer.QuestionID = answerRequest.QuestionId;
        
        if(answerRequest.CreatedDate.HasValue) existingAnswer.CreateDate = answerRequest.CreatedDate;
        
        await _answerRepository.UpdateAsync(answerId, existingAnswer);
        return existingAnswer.ToReponse();
    }

    public async Task<bool> DeleteAnswer(string answerId, string accessToken)
    {
        var user = await _currentUser.ResolveAsync(accessToken);
        if (!AuthorizeHelper.AuthorizeForEmployee(user))
        {
            throw new UnauthorizedAccessException("Bạn không có quyền để sử dụng API này");
        }
        var existingAnswer = await  _answerRepository.GetByIdAsync(answerId);
        if (existingAnswer == null)
        {
            throw new KeyNotFoundException($"Không tìm thấy câu trả lời với ID: {answerId}");
        }
        await _answerRepository.DeleteAsync(answerId);
        return true;
    }

    private static void ValidateDisplayOrder(int? displayOrder)
    {
        if (displayOrder is < 0)
            throw new ArgumentException("Thứ tự hiển thị phải là số không âm.");
    }

    private static string? EmptyToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
