using Microsoft.EntityFrameworkCore;
using SaleReportService.Data;
using SaleReportService.Models;

namespace SaleReportService.Repositories;

public interface ISaleReportRepository
{
    Task<SaleReport> AddAsync(SaleReport report);
    Task<SaleReport?> GetLatestAsync();
}

public class SaleReportRepository : ISaleReportRepository
{
    private readonly SaleReportDbContext _context;

    public SaleReportRepository(SaleReportDbContext context)
    {
        _context = context;
    }

    public async Task<SaleReport> AddAsync(SaleReport report)
    {
        await _context.SaleReports.AddAsync(report);
        await _context.SaveChangesAsync();
        return report;
    }

    public async Task<SaleReport?> GetLatestAsync()
    {
        return await _context.SaleReports
            .AsNoTracking()
            .OrderByDescending(r => r.GeneratedDate)
            .ThenByDescending(r => r.SaleReportId)
            .FirstOrDefaultAsync();
    }
}
