import { ChangeDetectorRef, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe, NgClass } from '@angular/common';
import { ApiService, Guest, GuestCard, Stay } from './api.service';

@Component({
  selector: 'app-root',
  imports: [FormsModule, DatePipe, NgClass],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App implements OnInit {
  private api = inject(ApiService);
  private cdr = inject(ChangeDetectorRef);

  tab = signal<'checkin' | 'stays' | 'export'>('checkin');
  docTypes = signal<{ code: string; label: string }[]>([]);
  stays = signal<Stay[]>([]);
  exportStay = signal<Stay | null>(null);
  cards = signal<GuestCard[]>([]);
  savedMessage = signal('');
  copiedKey = signal('');
  error = signal('');

  form = {
    email: '',
    phone: '',
    arrival: '',
    departure: '',
  };
  guests: Guest[] = [];

  async ngOnInit() {
    this.form.arrival = this.nowLocal();
    this.addGuest();
    try {
      this.docTypes.set(await this.api.docTypes());
      await this.refreshStays();
    } catch (e) {
      this.error.set('Backend not reachable. Start the jar first, then reload.');
    }
    this.cdr.markForCheck();
  }

  private nowLocal(): string {
    const d = new Date();
    d.setMinutes(d.getMinutes() - d.getTimezoneOffset());
    return d.toISOString().slice(0, 16);
  }

  async refreshStays() {
    this.stays.set(await this.api.stays());
    this.cdr.markForCheck();
  }

  addGuest() {
    this.guests.push({ fullName: '', docType: 'CC', docNumber: '' });
  }

  removeGuest(i: number) {
    this.guests.splice(i, 1);
  }

  async submit() {
    this.error.set('');
    this.savedMessage.set('');
    const stay: Stay = {
      email: this.form.email,
      phone: this.form.phone,
      arrival: this.form.arrival,
      departure: this.form.departure,
      guests: this.guests.filter((g) => g.fullName.trim() && g.docNumber.trim()),
    };
    if (!stay.guests.length) {
      this.error.set('Add at least one guest with name and ID.');
      return;
    }
    try {
      const saved = await this.api.createStay(stay);
      this.savedMessage.set(
        `Checked in ${saved.guests.length} guest(s), stay #${saved.id}. Saved to your local SQLite file.`
      );
      this.guests = [];
      this.addGuest();
      this.form = { email: '', phone: '', arrival: this.nowLocal(), departure: '' };
      await this.refreshStays();
    } catch (e) {
      this.error.set('Save failed: ' + (e as Error).message);
    }
    this.cdr.markForCheck();
  }

  async remove(stay: Stay) {
    if (!stay.id) return;
    await this.api.deleteStay(stay.id);
    await this.refreshStays();
  }

  async openExport(stay: Stay) {
    this.exportStay.set(stay);
    this.cards.set(await this.api.exportCards(stay.id!));
    this.tab.set('export');
    this.cdr.markForCheck();
  }

  async copy(field: { label: string; value: string }, guestId: number) {
    if (!field.value) return;
    await navigator.clipboard.writeText(field.value);
    this.copiedKey.set(`${guestId}:${field.label}`);
    this.cdr.markForCheck();
    setTimeout(() => {
      this.copiedKey.set('');
      this.cdr.markForCheck();
    }, 1200);
  }
}
