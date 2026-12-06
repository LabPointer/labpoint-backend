using DTOs.Common;
using Backend.Handler;
using Core.Data;
using DTOs.Subject;
using Microsoft.EntityFrameworkCore;
using Models.Subject;

namespace Backend.Services;

public interface ISubjectService
{
    public Task<List<SubjectResponseDTO>> GetSubjects(SubjectRequestDTO query);
    public Task AdminCreateSubject(SubjectCreateRequestDTO data);
    public Task AdminEditSubject(SubjectEditRequestDTO data);
    public Task AdminDeleteSubject(AdminDeleteRequestDTO data);
}

public class SubjectService(AppDbContext dbCtx) : ISubjectService
{
    public async Task<List<SubjectResponseDTO>> GetSubjects(SubjectRequestDTO query)
    {
        var subjectQuery = dbCtx.Subjects.AsNoTracking();
        if (query.Enabled.HasValue)
        {
            subjectQuery = subjectQuery.Where(s => s.Enabled == query.Enabled);
        }
        if (!string.IsNullOrEmpty(query.Name))
        {
            subjectQuery = subjectQuery.Where(s => s.Name.ToLower().Contains(query.Name.ToLower()));
        }

        var subjects = await subjectQuery
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Id)
            .Skip(query.Offset)
            .Take(query.Limit + 1)
            .Select(s => new SubjectResponseDTO(s.Id, s.Name, s.Enabled))
            .ToListAsync();
        
        if (subjects.Count == 0)
            throw new ResourceNotFoundException("Nenhuma disciplina encontrada");

        return subjects;
    }
    
    public async Task AdminCreateSubject(SubjectCreateRequestDTO data)
    {
        var subject = new SubjectModel{ Name = data.Name, Enabled = data.Enabled };
        await dbCtx.Subjects.AddAsync(subject);
        await dbCtx.SaveChangesAsync();
    }
    
    public async Task AdminEditSubject(SubjectEditRequestDTO data)
    {
        var subject = await dbCtx.Subjects.FindAsync(data.Id);
        if (subject is null)
            throw new ResourceNotFoundException("Disciplina não encontrada");

        if (string.IsNullOrWhiteSpace(data.Name) && data.Enabled is null)
            throw new BadRequestException("Nenhum campo para atualizar foi fornecido");

        subject.Name = data.Name ?? subject.Name;
        subject.Enabled = data.Enabled ?? subject.Enabled;
        await dbCtx.SaveChangesAsync();
    }

    public async Task AdminDeleteSubject(AdminDeleteRequestDTO data)
    {
        var subject = await dbCtx.Subjects.AsNoTracking().FirstOrDefaultAsync(s => s.Id == data.Id);
        if (subject is null)
            throw new ResourceNotFoundException("Matéria não encontrada.");

        PermanentDeletion.EnsureConfirmed(subject.Name, data.ConfirmName);

        // Os vínculos com usuários e espaços caem em cascata; as contas e os espaços continuam.
        await dbCtx.Subjects.Where(s => s.Id == subject.Id).ExecuteDeleteAsync();
    }
}
