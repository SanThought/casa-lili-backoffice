import { Injectable } from '@angular/core';

export interface Guest {
  id?: number;
  fullName: string;
  docType: string;
  docNumber: string;
}

export interface Stay {
  id?: number;
  email: string;
  phone: string;
  arrival: string;
  departure: string;
  guests: Guest[];
}

export interface ExportField {
  label: string;
  value: string;
  collected: boolean;
}

export interface GuestCard {
  guestId: number;
  fullName: string;
  sire: ExportField[];
  tra: ExportField[];
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private base = '/api';

  private async req<T>(path: string, init?: RequestInit): Promise<T> {
    const res = await fetch(this.base + path, init);
    if (!res.ok) throw new Error(`${res.status} ${res.statusText}`);
    return res.status === 204 ? (undefined as T) : res.json();
  }

  docTypes(): Promise<{ code: string; label: string }[]> {
    return this.req('/meta/doc-types');
  }
  stays(): Promise<Stay[]> {
    return this.req('/stays');
  }
  createStay(stay: Stay): Promise<Stay> {
    return this.req('/stays', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(stay),
    });
  }
  deleteStay(id: number): Promise<void> {
    return this.req(`/stays/${id}`, { method: 'DELETE' });
  }
  exportCards(id: number): Promise<GuestCard[]> {
    return this.req(`/stays/${id}/export`);
  }
}
