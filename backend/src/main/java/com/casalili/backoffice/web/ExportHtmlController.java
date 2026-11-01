package com.casalili.backoffice.web;

import com.casalili.backoffice.model.Stay;
import com.casalili.backoffice.repo.StayRepository;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.PathVariable;
import org.springframework.web.bind.annotation.RestController;

import java.util.List;

/**
 * Self-contained downloadable HTML exports. Per stay (all guests) and per
 * guest. Each file has one-click copy buttons per field with a textarea
 * fallback for contexts where the clipboard API is unavailable (file://).
 * No external assets; opens anywhere.
 */
@RestController
public class ExportHtmlController {

    private final StayRepository repo;
    private final ExportController cards;

    public ExportHtmlController(StayRepository repo, ExportController cards) {
        this.repo = repo;
        this.cards = cards;
    }

    @GetMapping("/api/stays/{id}/export.html")
    public ResponseEntity<String> stayExportHtml(@PathVariable Long id) {
        return repo.findById(id).map(stay -> {
            String html = render("Casa Lili - stay #" + id + " export", cards.export(id).getBody());
            return ResponseEntity.ok()
                    .contentType(MediaType.TEXT_HTML)
                    .header(HttpHeaders.CONTENT_DISPOSITION,
                            "attachment; filename=\"casa-lili-stay-" + id + "-export.html\"")
                    .body(html);
        }).orElse(ResponseEntity.notFound().build());
    }

    @GetMapping("/api/stays/{stayId}/guests/{guestId}/export.html")
    public ResponseEntity<String> guestExportHtml(@PathVariable Long stayId, @PathVariable Long guestId) {
        return repo.findById(stayId).map(stay -> {
            List<ExportController.GuestCard> all = cards.export(stayId).getBody();
            List<ExportController.GuestCard> one = all.stream()
                    .filter(c -> c.guestId().equals(guestId)).toList();
            if (one.isEmpty()) return ResponseEntity.notFound().<String>build();
            String name = one.get(0).fullName();
            String html = render("Casa Lili - " + esc(name) + " - guest export (stay #" + stayId + ")", one);
            return ResponseEntity.ok()
                    .contentType(MediaType.TEXT_HTML)
                    .header(HttpHeaders.CONTENT_DISPOSITION,
                            "attachment; filename=\"casa-lili-stay-" + stayId + "-guest-" + guestId + "-export.html\"")
                    .body(html);
        }).orElse(ResponseEntity.notFound().build());
    }

    private String render(String title, List<ExportController.GuestCard> guestCards) {
        StringBuilder sb = new StringBuilder();
        sb.append("<!doctype html><html lang=\"es\"><head><meta charset=\"utf-8\">")
          .append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
          .append("<title>").append(title).append("</title>")
          .append("<style>")
          .append("body{font-family:system-ui,-apple-system,sans-serif;max-width:900px;margin:0 auto;padding:16px;color:#1d2129}")
          .append("h1{font-size:1.2rem}h2{color:#1d4ed8;font-size:1rem;margin-top:24px}")
          .append(".hint{color:#666;font-size:.85rem}")
          .append(".cards{display:flex;gap:16px;flex-wrap:wrap}")
          .append(".card{flex:1;min-width:280px;border:1px solid #e0e2e6;border-radius:8px;overflow:hidden}")
          .append(".card h3{margin:0;padding:8px 12px;background:#f4f5f7;font-size:.85rem}")
          .append("table{width:100%;border-collapse:collapse;font-size:.9rem}")
          .append("td{padding:8px 12px;border-top:1px solid #eee;vertical-align:top}")
          .append("td.l{color:#555;font-size:.8rem;width:38%}")
          .append("td.v{font-weight:500}")
          .append("td.b{width:44px;text-align:right}")
          .append("tr.gap td{color:#999;background:#fafafa}")
          .append("button{border:none;background:none;color:#1d4ed8;cursor:pointer;font-size:.78rem;padding:0}")
          .append("button:hover{text-decoration:underline}")
          .append("</style></head><body>")
          .append("<h1>").append(title).append("</h1>")
          .append("<p class=\"hint\">Click copy on any field, then paste it into the portal by hand. Greyed rows are portal fields this skeleton does not collect yet.</p>");
        for (ExportController.GuestCard c : guestCards) {
            sb.append("<h2>").append(esc(c.fullName())).append("</h2><div class=\"cards\">");
            sb.append(cardHtml("SIRE card", c.sire()));
            sb.append(cardHtml("TRA card", c.tra()));
            sb.append("</div>");
        }
        sb.append("<script>")
          .append("async function copyVal(btn){")
          .append("var v=btn.closest('tr').querySelector('.v').textContent;")
          .append("try{await navigator.clipboard.writeText(v);}catch(e){")
          .append("var ta=document.createElement('textarea');ta.value=v;ta.style.position='fixed';ta.style.opacity='0';")
          .append("document.body.appendChild(ta);ta.select();document.execCommand('copy');document.body.removeChild(ta);}")
          .append("var t=btn.textContent;btn.textContent='copied';setTimeout(function(){btn.textContent=t;},1200);}")
          .append("</script>")
          .append("</body></html>");
        return sb.toString();
    }

    private String cardHtml(String title, List<ExportController.Field> fields) {
        StringBuilder sb = new StringBuilder();
        sb.append("<div class=\"card\"><h3>").append(title).append("</h3><table>");
        for (ExportController.Field f : fields) {
            sb.append("<tr").append(f.collected() ? "" : " class=\"gap\"").append(">")
              .append("<td class=\"l\">").append(esc(f.label())).append("</td>")
              .append("<td class=\"v\">").append(f.collected() ? esc(f.value()) : "not collected yet").append("</td>")
              .append("<td class=\"b\">");
            if (f.collected()) {
                sb.append("<button type=\"button\" onclick=\"copyVal(this)\">copy</button>");
            }
            sb.append("</td></tr>");
        }
        sb.append("</table></div>");
        return sb.toString();
    }

    private String esc(String s) {
        if (s == null) return "";
        return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
                .replace("\"", "&quot;").replace("'", "&#39;");
    }
}
