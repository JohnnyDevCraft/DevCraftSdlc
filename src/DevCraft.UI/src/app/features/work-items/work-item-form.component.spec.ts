import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { WorkItemFormComponent } from './work-item-form.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';

async function render() {
  const api = {
    list: vi.fn().mockResolvedValue([{ id: 'p1', name: 'Api' }, { id: 'p2', name: 'Web' }]),
    createWorkItem: vi.fn().mockResolvedValue({ id: 'w9' }),
  };
  await TestBed.configureTestingModule({
    imports: [WorkItemFormComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }, { provide: DialogService, useValue: { error: vi.fn(), confirm: vi.fn() } }],
  }).compileComponents();
  const fixture = TestBed.createComponent(WorkItemFormComponent);
  fixture.detectChanges();
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  return { fixture, api, element: fixture.nativeElement as HTMLElement };
}

async function settle(fixture: { detectChanges: () => void; whenStable: () => Promise<unknown> }) {
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('WorkItemForm', () => {
  it('saves Projects with Writes or Reference Only', async () => {
    const { fixture, api, element } = await render();
    const selects = element.querySelectorAll('[data-form-projects] select');
    const project = selects[0] as HTMLSelectElement;
    const kind = selects[1] as HTMLSelectElement;

    project.value = project.options[2].value;
    project.dispatchEvent(new Event('change'));
    kind.value = kind.options[1].value;
    kind.dispatchEvent(new Event('change'));
    await settle(fixture);
    (element.querySelector('[data-form-projects] .project-link-add button') as HTMLButtonElement).click();
    await settle(fixture);

    const name = element.querySelector('form input[type="text"]') as HTMLInputElement;
    name.value = 'New work';
    name.dispatchEvent(new Event('input'));
    await settle(fixture);
    (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await settle(fixture);

    expect(api.createWorkItem).toHaveBeenCalledWith(expect.objectContaining({ name: 'New work', projects: [{ projectId: 'p2', writes: false }] }));
  });
});
