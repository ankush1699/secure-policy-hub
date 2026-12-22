import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-root',
  imports: [MatToolbarModule, RouterLink, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip" href="#content">Skip to content</a>
    <mat-toolbar>
      <a class="brand" routerLink="/">SecurePolicyHub</a>
    </mat-toolbar>
    <main id="content" tabindex="-1">
      <router-outlet />
    </main>
  `,
  styles: `
    .brand {
      color: inherit;
      font-weight: 600;
      text-decoration: none;
    }
    .skip {
      position: absolute;
      left: -9999px;
    }
    .skip:focus {
      left: 1rem;
      top: 1rem;
      z-index: 10;
      background: var(--mat-sys-surface);
      padding: 0.5rem 1rem;
    }
    main {
      display: block;
      max-width: 72rem;
      margin: 0 auto;
      padding: 2rem 1rem;
      outline: none;
    }
  `,
})
export class App {}
