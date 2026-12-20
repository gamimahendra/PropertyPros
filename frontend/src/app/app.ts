import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ConfirmHostComponent, ToastHostComponent } from './shared/components/overlays.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, ToastHostComponent, ConfirmHostComponent],
  template: '<router-outlet /><app-toast-host /><app-confirm-host />',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class App {}
