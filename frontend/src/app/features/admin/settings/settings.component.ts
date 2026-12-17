import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { IconComponent } from '../../../shared/components/icon.component';
import { PageHeaderComponent } from '../../../shared/components/ui.components';
import { FieldErrorComponent } from '../../../shared/components/overlays.component';
import { AdminApi } from '../../../core/services/data.services';
import { AuthService } from '../../../core/services/auth.service';
import { API_URL, ApiClient } from '../../../core/services/api.service';
import { ConfirmService, NotifyService, SeoService } from '../../../core/services/ui.services';
import { SettingsService } from '../../../core/services/settings.service';
import { readImageAsDataUrl } from '../../../shared/components/image-utils';
import { RouterLink } from '@angular/router';
import { Amenity, Locality } from '../../../core/models/models';
import { AREA_UNITS, AreaUnit, PriceStyle, formatArea, formatPrice } from '../../../core/utils/format';
import { AppValidators } from '../../../core/utils/validators';
import { fieldErrors, problemMessage } from '../../../core/utils/errors';
import { applyServerErrors } from '../../../core/utils/validators';
import { loadOnChange } from '../shared/admin-helpers';
import { environment } from '../../../../environments/environment';

@Component({
  selector: 'app-settings',
  imports: [RouterLink, ReactiveFormsModule, IconComponent, PageHeaderComponent, FieldErrorComponent],
  templateUrl: './settings.component.html',
  styles: [`
    .st-grid{display:grid;grid-template-columns:1fr 1fr;gap:20px;align-items:start}@media (max-width:1000px){.st-grid{grid-template-columns:1fr}}
    .mini-form{display:grid;grid-template-columns:1fr 1fr auto;gap:10px;align-items:start;margin-bottom:14px}@media (max-width:560px){.mini-form{grid-template-columns:1fr}}
    .loc-list{max-height:340px;overflow:auto;margin:0;padding:0;list-style:none}
    .loc-list li{display:flex;align-items:center;gap:10px;padding:9px 0;border-bottom:1px solid var(--pp-ink-100);font-size:var(--pp-text-sm)}
    .loc-list li .grow{flex:1;min-width:0}.loc-list .off{opacity:.55}
    .usage{height:8px;background:var(--pp-ink-100);border-radius:999px;overflow:hidden;margin:8px 0}.usage span{display:block;height:100%;background:var(--pp-blue-600)}
    .danger-zone{border-color:rgba(220,47,60,.3)}
    .logo-row{display:flex;gap:14px;align-items:center;flex-wrap:wrap}
    .logo-prev{width:72px;height:72px;border:1px dashed var(--pp-ink-300);border-radius:12px;display:grid;place-items:center;background:var(--pp-ink-50);overflow:hidden}
    .logo-prev img{max-width:100%;max-height:100%;object-fit:contain}
    .span-all{grid-column:1/-1}
    .preview{background:var(--pp-ink-50);border-radius:10px;padding:10px 12px;font-size:var(--pp-text-sm)}`],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SettingsComponent {
  readonly auth = inject(AuthService);
  private readonly admin = inject(AdminApi);
  private readonly api = inject(ApiClient);
  private readonly notify = inject(NotifyService);
  private readonly confirm = inject(ConfirmService);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly settingsSvc = inject(SettingsService);
  readonly tileUrl = environment.map.tileUrl;
  readonly canManage = computed(() => this.auth.can('properties.verify'));
  readonly apiUrl = API_URL;
  readonly connection = signal<'checking' | 'ok' | 'down'>('checking');

  readonly localities = loadOnChange(signal(0), () => this.admin.localityDetails());
  readonly amenities = loadOnChange(signal(0), () => this.admin.allAmenities());

  readonly locForm = this.fb.group({ name: ['', [Validators.required, Validators.minLength(2)]], city: ['Ahmedabad', Validators.required] });
  readonly amForm = this.fb.group({ name: ['', [Validators.required, Validators.minLength(2)]], category: ['Lifestyle', Validators.required] });
  readonly categories = ['Convenience', 'Safety', 'Lifestyle', 'Green', 'Commercial'];

  readonly canEditCompany = computed(() => this.auth.hasRole('Admin'));
  readonly areaUnits = (Object.keys(AREA_UNITS) as AreaUnit[]).map(id => ({ id, name: AREA_UNITS[id].label }));
  readonly logo = signal<string | null>(this.settingsSvc.settings().logoDataUrl);
  readonly logoError = signal<string | null>(null);
  readonly saving = signal(false);

  readonly companyForm = this.fb.group({
    name: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(40)]],
    legalName: ['', [Validators.maxLength(80)]],
    tagline: ['', [Validators.maxLength(120)]],
    phone: ['', [Validators.required, AppValidators.phone]],
    whatsapp: ['', [AppValidators.phone]],
    email: ['', [Validators.required, AppValidators.email]],
    address: ['', [Validators.required, Validators.maxLength(200)]],
    hours: ['', [Validators.maxLength(100)]],
    rera: ['', [Validators.maxLength(60)]]
  });
  readonly displayForm = this.fb.group({ priceStyle: ['lakh' as PriceStyle], areaUnit: ['sqft' as AreaUnit] });
  readonly displayValue = signal(this.displayForm.getRawValue());
  readonly pricePreview = computed(() => {
    const style = this.displayValue().priceStyle;
    return style === 'full' ? '₹ 52,00,000 · ₹ 1,25,00,000 · ₹ 25,000 / month' : '₹ 52 Lakh · ₹ 1.25 Cr · ₹ 25,000 / month';
  });
  readonly areaPreview = computed(() => formatArea(1200, this.displayValue().areaUnit));

  constructor() {
    inject(SeoService).set({ title: 'Settings', noIndex: true });
    this.fillForms();
    this.displayForm.valueChanges.subscribe(() => this.displayValue.set(this.displayForm.getRawValue()));
    if (!this.canEditCompany()) this.companyForm.disable();
    this.checkConnection();
  }

  checkConnection(): void {
    this.connection.set('checking');
    this.api.get('/settings').subscribe({ next: () => this.connection.set('ok'), error: () => this.connection.set('down') });
  }

  private fillForms(): void {
    const s = this.settingsSvc.settings();
    this.companyForm.reset({ ...s.company, whatsapp: s.company.whatsapp ?? '' });
    this.displayForm.reset({ priceStyle: s.priceStyle, areaUnit: s.areaUnit });
    this.displayValue.set(this.displayForm.getRawValue());
    this.logo.set(s.logoDataUrl);
  }

  async pickLogo(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    this.logoError.set(null);
    if (!file) return;
    if (!/^image\/(png|jpe?g|webp)$/.test(file.type)) { this.logoError.set('Choose a PNG, JPG or WebP image.'); return; }
    if (file.size > 3 * 1024 * 1024) { this.logoError.set('The logo must be smaller than 3 MB.'); return; }
    try {
      this.logo.set(await readImageAsDataUrl(file, 256, 0.9));
    } catch {
      this.logoError.set('That image could not be read. Try another file.');
    }
  }

  saveCompany(): void {
    if (this.companyForm.invalid) { this.companyForm.markAllAsTouched(); this.notify.error('Check the highlighted company fields.'); return; }
    this.saving.set(true);
    this.settingsSvc.save({ ...this.settingsSvc.settings(), company: this.companyForm.getRawValue(), logoDataUrl: this.logo() }).subscribe({
      next: () => { this.saving.set(false); this.companyForm.markAsPristine(); this.notify.success('Company details saved — the website header, footer and contact page now use them'); },
      error: e => { this.saving.set(false); applyServerErrors(this.companyForm, fieldErrors(e)); this.notify.error(problemMessage(e) ?? 'The settings could not be saved.'); }
    });
  }

  saveDisplay(): void {
    const v = this.displayForm.getRawValue();
    this.settingsSvc.save({ ...this.settingsSvc.settings(), priceStyle: v.priceStyle, areaUnit: v.areaUnit }).subscribe({
      next: () => { this.displayForm.markAsPristine(); this.notify.success(`Display preferences saved (e.g. ${formatPrice(5200000)} · ${formatArea(1200)})`); },
      error: e => this.notify.error(problemMessage(e) ?? 'The settings could not be saved.')
    });
  }

  async resetSettings(): Promise<void> {
    const ok = await this.confirm.confirm({ title: 'Restore default settings?', message: 'Company details, logo and display preferences go back to the original PropertyPro values. Your properties, leads and other data are not affected.', confirmText: 'Restore defaults' });
    if (!ok) return;
    this.settingsSvc.reset().subscribe({
      next: () => { this.fillForms(); this.notify.success('Default settings restored'); },
      error: e => this.notify.error(problemMessage(e) ?? 'Could not restore the defaults.')
    });
  }

  addLocality(): void {
    if (this.locForm.invalid) { this.locForm.markAllAsTouched(); return; }
    const v = this.locForm.getRawValue();
    const centre = v.city.toLowerCase().includes('gandhinagar') ? [23.2156, 72.6369] : environment.map.defaultCenter;
    this.admin.saveLocality(null, { name: v.name, city: v.city, latitude: centre[0]!, longitude: centre[1]!, isActive: true }).subscribe({
      next: l => { this.notify.success(`${l.name} added`); this.locForm.reset({ name: '', city: v.city }); },
      error: e => { applyServerErrors(this.locForm, fieldErrors(e)); this.notify.error(problemMessage(e) ?? 'Failed'); }
    });
  }
  toggleLocality(l: Locality): void {
    this.admin.saveLocality(l.id, { name: l.name, city: l.city, latitude: l.latitude, longitude: l.longitude, isActive: !l.isActive })
      .subscribe({ next: () => this.notify.success(`${l.name} ${l.isActive ? 'hidden from' : 'shown in'} search filters`), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }

  addAmenity(): void {
    if (this.amForm.invalid) { this.amForm.markAllAsTouched(); return; }
    const v = this.amForm.getRawValue();
    this.admin.saveAmenity(null, { name: v.name, category: v.category, icon: 'check-circle', isActive: true }).subscribe({
      next: () => { this.notify.success(`${v.name} added`); this.amForm.reset({ name: '', category: v.category }); },
      error: e => { applyServerErrors(this.amForm, fieldErrors(e)); this.notify.error(problemMessage(e) ?? 'Failed'); }
    });
  }
  toggleAmenity(a: Amenity): void {
    this.admin.saveAmenity(a.id, { name: a.name, icon: a.icon, category: a.category, isActive: !a.isActive })
      .subscribe({ next: () => this.notify.success('Amenity updated'), error: e => this.notify.error(problemMessage(e) ?? 'Failed') });
  }
}
