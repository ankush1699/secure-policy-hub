import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StatusPage } from './status-page';

describe('StatusPage', () => {
  let fixture: ComponentFixture<StatusPage>;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [StatusPage],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    fixture = TestBed.createComponent(StatusPage);
    http = TestBed.inject(HttpTestingController);
    TestBed.tick();
  });

  const text = () => (fixture.nativeElement as HTMLElement).textContent;

  it('shows what the API reports', async () => {
    http
      .expectOne('/api/v1/system/status')
      .flush({ apiAvailable: true, databaseAvailable: false, checkedAt: '2026-01-01T00:00:00Z' });
    await fixture.whenStable();

    expect(text()).toContain('Available');
    expect(text()).toContain('Unavailable');
  });

  it('explains when the API cannot be reached', async () => {
    http.expectOne('/api/v1/system/status').flush(null, { status: 503, statusText: 'Unavailable' });
    await fixture.whenStable();

    expect(text()).toContain('The API cannot be reached');
  });
});
