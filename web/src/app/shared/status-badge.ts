import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The status in words. The colour only repeats what the text already says. */
@Component({
  selector: 'app-status-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span [attr.data-status]="status()">{{ status() }}</span>`,
  styles: `
    span {
      display: inline-block;
      padding: 0.125rem 0.625rem;
      border-radius: 1rem;
      font: var(--mat-sys-label-large);
      background: var(--mat-sys-surface-container-high);
      color: var(--mat-sys-on-surface);
    }
    [data-status='Active'] {
      background: color-mix(in srgb, var(--mat-sys-primary) 16%, var(--mat-sys-surface));
      color: var(--mat-sys-on-primary-container);
    }
    [data-status='Quoted'] {
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
    }
    [data-status='Cancelled'] {
      background: var(--mat-sys-error-container);
      color: var(--mat-sys-on-error-container);
    }
  `,
})
export class StatusBadge {
  readonly status = input.required<string>();
}
