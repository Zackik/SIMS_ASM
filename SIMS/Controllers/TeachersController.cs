using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize(Roles = "Administrator")]
public sealed class TeachersController(ITeacherService teachers, IScheduleService schedules, ITeacherReviewService reviews) : Controller
{
    public async Task<IActionResult> Index(string? search = null)
    {
        ViewBag.Search = search;
        var list = await teachers.GetAllAsync(search);
        var allSchedules = await schedules.GetAllDetailsAsync();
        ViewBag.ScheduleCountByCode = allSchedules
            .GroupBy(s => s.Schedule.TeacherCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        ViewBag.ReviewSummaries = await reviews.GetSummariesByTeacherAsync();
        return View(list);
    }

    public async Task<IActionResult> Reviews(string id)
    {
        var teacher = await teachers.GetAsync(id);
        if (teacher is null) return NotFound();
        ViewBag.Teacher = teacher;
        return View(await reviews.GetByTeacherAsync(teacher.TeacherCode));
    }

    public IActionResult Create() => View(new Teacher());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Teacher teacher, string? initialPassword = null)
    {
        if (!ModelState.IsValid) return View(teacher);
        teacher.Id = "";
        var result = await teachers.SaveAsync(teacher, initialPassword);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(teacher); }
        var pwNote = string.IsNullOrWhiteSpace(initialPassword) ? "Teacher123!" : initialPassword;
        TempData["Success"] = $"Teacher created. Login email: {teacher.Email} (initial password: {pwNote}).";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(string id)
    {
        var teacher = await teachers.GetAsync(id);
        return teacher is null ? NotFound() : View(teacher);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, Teacher teacher, string? initialPassword = null)
    {
        if (id != teacher.Id) return BadRequest();
        if (!ModelState.IsValid) return View(teacher);
        var result = await teachers.SaveAsync(teacher, initialPassword);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(teacher); }
        TempData["Success"] = "Teacher updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var result = await teachers.DeleteAsync(id);
        if (result.Ok)
            TempData["Success"] = "Teacher deleted.";
        else
            TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }
}
