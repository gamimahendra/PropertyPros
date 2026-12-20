import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from './icon.component';
import { AvatarComponent } from './ui.components';
import { AgentCard } from '../../core/models/models';
import { telLink, whatsappLink, mailLink } from '../../core/utils/format';
import { EnquiryDialogService } from './enquiry-dialog.service';

/** Agent contact card — used on the agents page and in the property-details sidebar. */
@Component({
  selector: 'app-agent-card',
  imports: [IconComponent, AvatarComponent, RouterLink],
  template: `
    @let a = agent();
    <div class="ac" [class.ac--row]="layout() === 'row'">
      <div class="ac__who">
        <app-avatar [name]="a.fullName" [src]="a.photoUrl" [size]="layout() === 'row' ? 'md' : 'lg'" />
        <div class="ac__meta">
          <div class="ac__name">{{ a.fullName }} <app-icon name="verified" [size]="15" class="ac__tick" /></div>
          <div class="ac__role">{{ a.designation }}</div>
          <a class="ac__phone" [href]="tel()"><app-icon name="phone" [size]="13" /> {{ a.phone }}</a>
        </div>
      </div>
      @if (layout() === 'card') {
        <div class="ac__stats">
          <div><strong>{{ a.experienceYears }}+</strong><span>Years</span></div>
          <div><strong>{{ a.activeListings }}</strong><span>Listings</span></div>
          <div><strong>{{ a.dealsClosed }}</strong><span>Deals</span></div>
        </div>
        @if (a.specialization) { <p class="ac__spec"><app-icon name="target" [size]="13" /> {{ a.specialization }}</p> }
        @if (a.languages) { <p class="ac__spec"><app-icon name="globe" [size]="13" /> {{ a.languages }}</p> }
      }
      <div class="ac__actions">
        <a class="btn btn--soft-green btn--sm" [href]="wa()" target="_blank" rel="noopener"><app-icon name="whatsapp" [size]="14" /> Chat on WhatsApp</a>
        @if (layout() === 'card') {
          <a class="btn btn--outline btn--sm" [href]="mail()"><app-icon name="mail" [size]="14" /> Email</a>
          <button type="button" class="btn btn--accent btn--sm" (click)="dialog.open('callback', null, a.fullName)"><app-icon name="phone" [size]="14" /> Call back</button>
          @if (a.activeListings) { <a class="btn btn--outline-accent btn--sm" routerLink="/properties" [queryParams]="{ agentId: a.id }"><app-icon name="building" [size]="14" /> View {{ a.activeListings }} properties</a> }
        } @else {
          <a class="btn btn--outline-accent btn--sm" [routerLink]="['/agents']" [fragment]="'agent-' + a.id">View Profile</a>
        }
      </div>
    </div>`,
  styles: [`
    .ac{display:flex;flex-direction:column;gap:14px}
    .ac__who{display:flex;gap:12px;align-items:center}
    .ac__name{font:700 var(--pp-text-md)/1.2 var(--pp-font-heading);color:var(--pp-ink-900);display:flex;align-items:center;gap:6px}
    .ac__tick{color:var(--pp-blue-600)}
    .ac__role{font-size:var(--pp-text-xs);color:var(--pp-ink-500);margin:2px 0}
    .ac__phone{font-size:var(--pp-text-sm);font-weight:600;color:var(--pp-ink-700);display:inline-flex;gap:6px;align-items:center}
    .ac__stats{display:grid;grid-template-columns:repeat(3,1fr);background:var(--pp-ink-50);border-radius:10px;padding:10px 0;text-align:center}
    .ac__stats div{display:flex;flex-direction:column}.ac__stats div+div{border-left:1px solid var(--pp-border)}
    .ac__stats strong{font:800 1.1rem/1.2 var(--pp-font-heading);color:var(--pp-navy-900)}.ac__stats span{font-size:11px;color:var(--pp-ink-500)}
    .ac__spec{display:flex;gap:6px;align-items:flex-start;font-size:var(--pp-text-xs);color:var(--pp-ink-600);margin:0}
    .ac__actions{display:flex;gap:8px;flex-wrap:wrap}.ac__actions .btn{flex:1}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentCardComponent {
  readonly dialog = inject(EnquiryDialogService);
  readonly agent = input.required<AgentCard>();
  readonly layout = input<'card' | 'row'>('card');
  readonly context = input<string | null>(null);
  readonly tel = computed(() => telLink(this.agent().phone));
  readonly mail = computed(() => mailLink(this.agent().email, 'Property enquiry'));
  readonly wa = computed(() => whatsappLink(this.agent().whatsApp ?? this.agent().phone,
    this.context() ? `Hi ${this.agent().fullName}, I'm interested in ${this.context()}.` : `Hi ${this.agent().fullName}, I'm looking for a property. Can you help?`));
}
