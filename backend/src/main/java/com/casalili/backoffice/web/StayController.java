package com.casalili.backoffice.web;

import com.casalili.backoffice.model.Guest;
import com.casalili.backoffice.model.Stay;
import com.casalili.backoffice.repo.StayRepository;
import jakarta.validation.Valid;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import java.util.List;

@RestController
@RequestMapping("/api/stays")
public class StayController {
    private final StayRepository repo;

    public StayController(StayRepository repo) {
        this.repo = repo;
    }

    @GetMapping
    public List<Stay> all() {
        return repo.findAll();
    }

    @GetMapping("/{id}")
    public ResponseEntity<Stay> one(@PathVariable Long id) {
        return repo.findById(id).map(ResponseEntity::ok).orElse(ResponseEntity.notFound().build());
    }

    @PostMapping
    public Stay create(@Valid @RequestBody Stay stay) {
        stay.setId(null);
        for (Guest g : stay.getGuests()) {
            g.setId(null);
            g.setStay(stay);
        }
        return repo.save(stay);
    }

    @PutMapping("/{id}")
    public ResponseEntity<Stay> update(@PathVariable Long id, @Valid @RequestBody Stay in) {
        return repo.findById(id).map(existing -> {
            existing.setEmail(in.getEmail());
            existing.setPhone(in.getPhone());
            existing.setArrival(in.getArrival());
            existing.setDeparture(in.getDeparture());
            existing.getGuests().clear();
            for (Guest g : in.getGuests()) {
                g.setId(null);
                existing.addGuest(g);
            }
            return ResponseEntity.ok(repo.save(existing));
        }).orElse(ResponseEntity.notFound().build());
    }

    @DeleteMapping("/{id}")
    public ResponseEntity<Void> delete(@PathVariable Long id) {
        if (!repo.existsById(id)) return ResponseEntity.notFound().build();
        repo.deleteById(id);
        return ResponseEntity.noContent().build();
    }
}
