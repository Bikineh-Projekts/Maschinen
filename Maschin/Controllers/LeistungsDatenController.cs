using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using MaschinenDataein.Models.PaginatedModel;
using X.PagedList;


namespace MaschinenDataein.Controllers
{
    public class LeistungsdatenController : ControllerModel   // ← ControllerModel, nicht Controller!
    {
        public LeistungsdatenController(MaschinenDbContext context)
            : base(context, "Leistungsdaten")
        {
        }

        public IActionResult Index()
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Data", "Leistungsdaten");
            ViewData["IsShowId"] = true;
            return View();
        }

        public IActionResult Data(int pageNumber)
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Index", "Leistungsdaten");

            var aktiveMaschinenIds = DropDownListHelper.GetAktiveMaschinen(_context).Select(m => m.Id).ToList();

            var query = _context.Leistungsdaten
                .Include(x => x.Maschine)
                .ImZeitraum(model.DatumVon, model.DatumBis)
                .FuerAktiveMaschinen(model.MaschinenId, aktiveMaschinenIds)
                .NeuesteZuerst();

            if (pageNumber <= 0) pageNumber = 1;

            // Nur die aktuelle Seite aus der Datenbank laden
            var pagedList = query.ToPagedList(pageNumber, 50);

            var modelView = pagedList
                .Select(x => new LeistungsdatenModelView(x)
                {
                    Name = ProgrammnamenHelper.GetName(x.MaschinenId, x.PRnummer)
                })
                .ToList();

            ViewData["PaginatedListItem"] = new PaginatedListItem(
                pagedList.PageNumber, pagedList.PageCount,
                pagedList.IsFirstPage, pagedList.IsLastPage, "Data")
            {
                TotalItemCount  = pagedList.TotalItemCount,
                FirstItemOnPage = pagedList.FirstItemOnPage,
                LastItemOnPage  = pagedList.LastItemOnPage
            };
            ViewData["IsShowId"] = true;

            return View("Index", modelView);
        }
    }
}
