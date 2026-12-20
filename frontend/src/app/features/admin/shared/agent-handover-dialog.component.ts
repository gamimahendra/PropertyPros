import { Observable } from 'rxjs';
import { ChangeDetectionStrategy, Component, computed, inject, output, signal } from '@angular/core';
import { ModalComponent } from '../../../shared/components/overlays.component';
import { IconComponent } from '../../../shared/components/icon.component';
import { AdminApi, AgentApi, AgentImpact } from '../../../core/services/data.services';
import { NotifyService } from '../../../core/services/ui.services';
import { LookupItem } from '../../../core/models/models';
import { problemMessage } from '../../../core/utils/errors';

type Mode = 'deactivate' | 'delete';

/**
 * Deactivate or delete an agent without leaving work orphaned: shows what is still assigned to them
 * (open leads, pending follow-ups, upcoming visits, listings, customers) and lets the admin pick who takes over.
 */
@Component({
  selector: 'app-agent-handover-dialog',
  imports: [ModalComponent, IconComponent],
  template: `
    <app-modal [open]="visible()" [title]="mode() === 'delete' ? 'Delete agent' : 'Deactivate agent'" [subtitle]="impact()?.agentName ?? null" width="520px" (closed)="visible.set(false)">
      @if (!impact()) {
        <p class="muted">Checking assignments…</p>
      } @else {
        @let i = impact()!;
        <p style="margin-top:0">{{ mode() === 'delete' ? 'Deleting' : 'Deactivating' }} <strong>{{ i.agentName }}</strong> {{ i.hasLogin ? 'disables their login and ' : '' }}moves their open work:</p>
        <ul class="ho-list">
          <li><strong>{{ i.openLeads }}</strong> open lead{{ i.openLeads === 1 ? '' : 's' }}</li>
          <li><strong>{{ i.pendingFollowUps }}</strong> pending follow-up{{ i.pendingFollowUps === 1 ? '' : 's' }}</li>
          <li><strong>{{ i.upcomingVisits }}</strong> scheduled site visit{{ i.upcomingVisits === 1 ? '' : 's' }}</li>
          <li><strong>{{ i.properties }}</strong> listing{{ i.properties === 1 ? '' : 's' }} (not sold / rented)</li>
          <li><strong>{{ i.customers }}</strong> assigned customer{{ i.customers === 1 ? '' : 's' }}</li>
        </ul>
        <div class="field mt-2"><label for="ho-to">Reassign to</label>
          <select id="ho-to" class="select" (change)="target.set($any($event.target).value ? +$any($event.target).value : null)">
            <option value="">Leave unassigned</option>
            @for (a of others(); track a.id) { <option [value]="a.id" [selected]="target() === a.id">{{ a.name }}</option> }
          </select>
          <span class="hint">{{ total() ? 'Closed deals and history keep ' + i.agentName + "'s name." : 'Nothing is currently assigned.' }}</span></div>
        @if (mode() === 'delete') { <div class="form-alert form-alert--warning mt-2"><app-icon name="alert" [size]="15" /> The agent profile is removed from lists and the website. The record is kept in the database (soft delete) so past deals still show the agent.</div> }
        @if (error()) { <div class="form-alert mt-2" role="alert"><app-icon name="alert" [size]="15" /> {{ error() }}</div> }
      }
      <div modal-footer>
        <button type="button" class="btn btn--outline" (click)="visible.set(false)">Cancel</button>
        <button type="button" class="btn" [class.btn--danger]="mode() === 'delete'" [class.btn--primary]="mode() !== 'delete'" [disabled]="busy() || !impact()" (click)="save()">
          {{ busy() ? 'Saving…' : mode() === 'delete' ? 'Delete agent' : 'Deactivate agent' }}</button>
      </div>
    </app-modal>`,
  styles: [`.ho-list{margin:8px 0 0;padding-left:18px;display:grid;gap:4px;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AgentHandoverDialogComponent {
  private readonly api = inject(AgentApi);
  private readonly admin = inject(AdminApi);
  private readonly notify = inject(NotifyService);
  readonly done = output<Mode>();
  readonly visible = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly mode = signal<Mode>('deactivate');
  readonly impact = signal<AgentImpact | null>(null);
  readonly agents = signal<LookupItem[]>([]);
  readonly target = signal<number | null>(null);
  readonly others = computed(() => this.agents().filter(a => a.id !== this.impact()?.agentId));
  readonly total = computed(() => { const i = this.impact(); return i ? i.openLeads + i.pendingFollowUps + i.upcomingVisits + i.properties + i.customers : 0; });

  open(agentId: number, mode: Mode): void {
    this.mode.set(mode);
    this.impact.set(null);
    this.target.set(null);
    this.error.set(null);
    this.busy.set(false);
    this.visible.set(true);
    this.admin.lookups().subscribe(l => this.agents.set(l.agents));
    this.api.impact(agentId).subscribe({ next: i => this.impact.set(i), error: e => this.error.set(problemMessage(e) ?? 'Could not load the agent.') });
  }

  save(): void {
    const i = this.impact();
    if (!i) return;
    this.busy.set(true);
    this.error.set(null);
    const req$: Observable<unknown> = this.mode() === 'delete' ? this.api.delete(i.agentId, this.target()) : this.api.deactivate(i.agentId, this.target());
    req$.subscribe({
      next: () => {
        this.busy.set(false);
        this.visible.set(false);
        const to = this.agents().find(a => a.id === this.target())?.name;
        this.notify.success(`${i.agentName} ${this.mode() === 'delete' ? 'deleted' : 'deactivated'}${this.total() ? (to ? ` · work moved to ${to}` : ' · work unassigned') : ''}`);
        this.done.emit(this.mode());
      },
      error: (e: unknown) => { this.busy.set(false); this.error.set(problemMessage(e) ?? 'Could not save.'); }
    });
  }
}
