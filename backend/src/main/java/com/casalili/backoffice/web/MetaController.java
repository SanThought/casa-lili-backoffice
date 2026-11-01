package com.casalili.backoffice.web;

import org.springframework.web.bind.annotation.GetMapping;
import org.springframework.web.bind.annotation.RequestMapping;
import org.springframework.web.bind.annotation.RestController;

import java.util.List;
import java.util.Map;

@RestController
@RequestMapping("/api/meta")
public class MetaController {
    @GetMapping("/doc-types")
    public List<Map<String, String>> docTypes() {
        return List.of(
                Map.of("code", "CC", "label", "CC - Cédula de ciudadanía"),
                Map.of("code", "CE", "label", "CE - Cédula de extranjería"),
                Map.of("code", "PA", "label", "PA - Pasaporte"),
                Map.of("code", "PEP", "label", "PEP - Permiso especial de permanencia"),
                Map.of("code", "PPT", "label", "PPT - Permiso por protección temporal"),
                Map.of("code", "TI", "label", "TI - Tarjeta de identidad"));
    }
}
