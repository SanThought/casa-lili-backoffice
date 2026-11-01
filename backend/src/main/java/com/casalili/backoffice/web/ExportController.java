package com.casalili.backoffice.web;

import com.casalili.backoffice.model.Guest;
import com.casalili.backoffice.model.Stay;
import com.casalili.backoffice.repo.StayRepository;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.PathVariable;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.List;

/**
 * Builds paste-ready per-guest cards from one stay record.
 * Rows marked collected=false are portal fields the lean skeleton does not
 * store yet; they are explicit gaps, not hidden compliance claims.
 */
@RestController
@RequestMapping("/api/stays/{id}/export")
public class ExportController {

    public record Field(String label, String value, boolean collected) {}
    public record GuestCard(Long guestId, String fullName, List<Field> sire, List<Field> tra) {}

    private static final DateTimeFormatter FMT = DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm");
    private static final String GAP = "";

    private final StayRepository repo;

    public ExportController(StayRepository repo) {
        this.repo = repo;
    }

    @GetMapping
    public ResponseEntity<List<GuestCard>> export(@PathVariable Long id) {
        return repo.findById(id).map(stay -> ResponseEntity.ok(cardsFor(stay)))
                .orElse(ResponseEntity.notFound().build());
    }

    private List<GuestCard> cardsFor(Stay stay) {
        List<GuestCard> cards = new ArrayList<>();
        String arrival = stay.getArrival() == null ? GAP : stay.getArrival().format(FMT);
        String departure = stay.getDeparture() == null ? GAP : stay.getDeparture().format(FMT);
        String email = stay.getEmail() == null ? GAP : stay.getEmail();
        String phone = stay.getPhone() == null ? GAP : stay.getPhone();
        for (Guest g : stay.getGuests()) {
            List<Field> sire = List.of(
                    new Field("Tipo de documento", g.getDocType(), true),
                    new Field("Número de documento", g.getDocNumber(), true),
                    new Field("Nombre completo", g.getFullName(), true),
                    new Field("Nacionalidad", GAP, false),
                    new Field("Fecha de nacimiento", GAP, false),
                    new Field("Correo", email, true),
                    new Field("Teléfono", phone, true),
                    new Field("Fecha de llegada", arrival, true),
                    new Field("Fecha de salida", departure, true));
            List<Field> tra = List.of(
                    new Field("Nombre completo", g.getFullName(), true),
                    new Field("Tipo de documento", g.getDocType(), true),
                    new Field("Número de documento", g.getDocNumber(), true),
                    new Field("Correo", email, true),
                    new Field("Teléfono", phone, true),
                    new Field("Fecha de llegada", arrival, true),
                    new Field("Fecha de salida", departure, true),
                    new Field("Motivo de viaje", GAP, false),
                    new Field("Ciudad de residencia", GAP, false));
            cards.add(new GuestCard(g.getId(), g.getFullName(), sire, tra));
        }
        return cards;
    }
}
