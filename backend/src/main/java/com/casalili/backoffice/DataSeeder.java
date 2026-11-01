package com.casalili.backoffice;

import com.casalili.backoffice.model.Guest;
import com.casalili.backoffice.model.Stay;
import com.casalili.backoffice.repo.StayRepository;
import org.springframework.boot.CommandLineRunner;
import org.springframework.stereotype.Component;

import java.time.LocalDateTime;

/** Seeds obviously fake guests so the prototype is explorable. No real data. */
@Component
public class DataSeeder implements CommandLineRunner {
    private final StayRepository repo;

    public DataSeeder(StayRepository repo) {
        this.repo = repo;
    }

    @Override
    public void run(String... args) {
        if (repo.count() > 0) return;

        Stay s1 = new Stay();
        s1.setEmail("test.group1@example.com");
        s1.setPhone("+57 300 000 0001");
        s1.setArrival(LocalDateTime.now().minusDays(1));
        s1.setDeparture(LocalDateTime.now().plusDays(2));
        s1.addGuest(fake("FAKE Ana Torres", "CC", "TEST-1001"));
        s1.addGuest(fake("FAKE Bruno Diaz", "CC", "TEST-1002"));
        repo.save(s1);

        Stay s2 = new Stay();
        s2.setEmail("test.group2@example.com");
        s2.setPhone("+1 555 0100");
        s2.setArrival(LocalDateTime.now());
        s2.setDeparture(LocalDateTime.now().plusDays(4));
        s2.addGuest(fake("FAKE Carla Meyer", "PA", "TEST-P9001"));
        repo.save(s2);
    }

    private Guest fake(String name, String docType, String docNumber) {
        Guest g = new Guest();
        g.setFullName(name);
        g.setDocType(docType);
        g.setDocNumber(docNumber);
        return g;
    }
}
