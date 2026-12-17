import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../shared/components/icon.component';
import { AgentCardComponent } from '../../../shared/components/agent-card.component';
import { EmptyStateComponent, ErrorStateComponent, LoadingStateComponent } from '../../../shared/components/ui.components';
import { PublicApi } from '../../../core/services/data.services';
import { SeoService } from '../../../core/services/ui.services';
import { AgentCard } from '../../../core/models/models';

@Component({
  selector: 'app-agents',
  imports: [RouterLink, IconComponent, AgentCardComponent, EmptyStateComponent, ErrorStateComponent, LoadingStateComponent],
  template: `
    <section class="page-hero">
      <div class="container">
        <nav class="crumbs"><a routerLink="/">Home</a><app-icon name="chevron-right" [size]="12" /><span>Agents</span></nav>
        <h1>Trusted Agents</h1>
        <p>RERA-registered property consultants with deep knowledge of Ahmedabad's neighbourhoods, builders and pricing.</p>
        <div class="ag-filters">
          <div class="search-inline">
            <app-icon name="search" [size]="16" />
            <input type="search" placeholder="Search by name, area or specialisation" [value]="q()" (input)="q.set($any($event.target).value)" aria-label="Search agents" />
          </div>
          <select class="select ag-sel" aria-label="Language" (change)="lang.set($any($event.target).value)">
            <option value="">Any language</option>@for (l of languages(); track l) { <option [value]="l">{{ l }}</option> }
          </select>
          <select class="select ag-sel" aria-label="Sort agents" (change)="sort.set($any($event.target).value)">
            <option value="experience">Most experienced</option><option value="deals">Most deals closed</option><option value="listings">Most listings</option><option value="name">Name A–Z</option>
          </select>
        </div>
        <div class="ag-chips" role="group" aria-label="Specialisation">
          @for (c of focusChips; track c.id) { <button type="button" class="chip" [class.is-active]="focus() === c.id" [attr.aria-pressed]="focus() === c.id" (click)="focus.set(c.id)">{{ c.label }}</button> }
        </div>
      </div>
    </section>
    <div class="container sec">
      @switch (state().status) {
        @case ('loading') { <app-loading-state variant="cards" [count]="6" /> }
        @case ('error') { <div class="card"><app-error-state (retry)="reload()" /></div> }
        @default {
          <div class="agent-grid">
            @for (a of filtered(); track a.id) {
              <div class="card card--pad card--hover" [id]="'agent-' + a.id"><app-agent-card [agent]="a" /></div>
            } @empty {
              <div class="card" style="grid-column:1/-1"><app-empty-state icon="users" title="No agents match your search" message="Try a different name or locality." /></div>
            }
          </div>
        }
      }
      <div class="join card card--pad">
        <div><h3>Are you a property consultant?</h3><p class="muted">Join PropertyPro and get verified leads, a CRM and marketing support.</p></div>
        <a routerLink="/contact" class="btn btn--primary">Partner With Us</a>
      </div>
    </div>`,
  styleUrl: '../info/info-pages.scss',
  styles: [`
    .agent-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:20px}
    @media (max-width:1024px){.agent-grid{grid-template-columns:repeat(2,minmax(0,1fr))}}
    @media (max-width:640px){.agent-grid{grid-template-columns:1fr}}
    .ag-filters{display:flex;gap:10px;flex-wrap:wrap;margin-top:20px}.ag-sel{width:190px;height:48px;border-radius:12px;border:0}
    .ag-chips{display:flex;gap:8px;flex-wrap:wrap;margin-top:14px}.ag-chips .chip{background:rgba(255,255,255,.12);color:#fff;border-color:rgba(255,255,255,.25)}
    .ag-chips .chip.is-active{background:#fff;color:var(--pp-navy-900)}
    @media (max-width:640px){.ag-sel{flex:1 1 calc(50% - 5px);width:auto}}
    .search-inline{display:flex;align-items:center;gap:10px;background:#fff;border-radius:12px;padding:0 14px;height:48px;flex:1 1 320px;max-width:460px;color:var(--pp-ink-500)}
    .search-inline input{border:0;outline:0;flex:1;font:inherit;color:var(--pp-ink-900);height:100%;background:transparent}
    .join{display:flex;justify-content:space-between;align-items:center;gap:16px;flex-wrap:wrap;margin-top:32px}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentsComponent {
  private readonly api = inject(PublicApi);
  readonly q = signal('');
  private readonly tick = signal(0);
  readonly state = signal<{ status: 'loading' | 'error' | 'ready'; items: AgentCard[] }>({ status: 'loading', items: [] });
  readonly lang = signal('');
  readonly sort = signal('experience');
  readonly focus = signal('');
  readonly focusChips = [
    { id: '', label: 'All' }, { id: 'apartment', label: 'Apartments' }, { id: 'villa', label: 'Villas & Penthouses' },
    { id: 'commercial', label: 'Commercial' }, { id: 'rent', label: 'Rentals' }, { id: 'plot', label: 'Plots & Land' }
  ];
  private readonly keywords: Record<string, string[]> = {
    apartment: ['apartment', 'flat'], villa: ['villa', 'penthouse', 'bungalow'], commercial: ['office', 'showroom', 'retail', 'commercial', 'shop'],
    rent: ['rental', 'rent', 'lease'], plot: ['plot', 'land']
  };
  readonly languages = computed(() => [...new Set(this.state().items.flatMap(a => (a.languages ?? '').split(',').map(x => x.trim()).filter(Boolean)))].sort());
  readonly filtered = computed(() => {
    const t = this.q().trim().toLowerCase(), lang = this.lang(), focus = this.focus();
    const list = this.state().items.filter(a =>
      (!t || [a.fullName, a.specialization, a.languages, a.designation].join(' ').toLowerCase().includes(t)) &&
      (!lang || (a.languages ?? '').includes(lang)) &&
      (!focus || (this.keywords[focus] ?? []).some(k => [a.specialization, a.designation].join(' ').toLowerCase().includes(k))));
    const s = this.sort();
    return [...list].sort((a, b) => s === 'deals' ? b.dealsClosed - a.dealsClosed : s === 'listings' ? b.activeListings - a.activeListings
      : s === 'name' ? a.fullName.localeCompare(b.fullName) : b.experienceYears - a.experienceYears);
  });

  constructor() {
    inject(SeoService).set({ title: 'Our Agents — Trusted Property Consultants in Ahmedabad', description: 'Meet PropertyPro’s RERA-registered agents for buying, selling, renting and commercial leasing in Ahmedabad.', url: '/agents' });
    this.reload();
  }

  reload(): void {
    this.state.set({ status: 'loading', items: [] });
    this.api.agents().subscribe({
      next: items => this.state.set({ status: 'ready', items }),
      error: () => this.state.set({ status: 'error', items: [] })
    });
  }
}
