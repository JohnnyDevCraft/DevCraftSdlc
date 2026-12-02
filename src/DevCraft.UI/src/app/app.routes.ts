import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'board' },
  {
    path: 'board',
    title: 'Board · DevCraft',
    loadComponent: () => import('./features/board/board.component').then((m) => m.BoardComponent),
  },
  {
    path: 'features/:id',
    title: 'Feature · DevCraft',
    loadComponent: () => import('./features/feature-detail/feature-detail.component').then((m) => m.FeatureDetailComponent),
  },
  {
    path: 'work-items',
    title: 'Work Items · DevCraft',
    loadComponent: () => import('./features/work-items/work-items.component').then((m) => m.WorkItemsComponent),
  },
  {
    path: 'work-items/new',
    title: 'New Work Item · DevCraft',
    loadComponent: () => import('./features/work-items/work-item-form.component').then((m) => m.WorkItemFormComponent),
  },
  {
    path: 'work-items/:id/edit',
    title: 'Edit Work Item · DevCraft',
    loadComponent: () => import('./features/work-items/work-item-form.component').then((m) => m.WorkItemFormComponent),
  },
  {
    path: 'work-items/:id',
    title: 'Work Item · DevCraft',
    loadComponent: () => import('./features/work-items/work-item-detail.component').then((m) => m.WorkItemDetailComponent),
  },
  {
    path: 'projects',
    title: 'Projects · DevCraft',
    loadComponent: () => import('./features/projects/projects.component').then((m) => m.ProjectsComponent),
  },
  {
    path: 'repo-groups',
    title: 'Repo Groups · DevCraft',
    loadComponent: () => import('./features/repo-groups/repo-groups.component').then((m) => m.RepoGroupsComponent),
  },
  {
    path: 'repo-groups/:id',
    title: 'Repo Group · DevCraft',
    loadComponent: () => import('./features/repo-groups/repo-group-detail.component').then((m) => m.RepoGroupDetailComponent),
  },
  {
    path: 'agents',
    title: 'Agents · DevCraft',
    loadComponent: () => import('./features/agents/agents.component').then((m) => m.AgentsComponent),
  },
  {
    path: 'library',
    title: 'Library · DevCraft',
    loadComponent: () => import('./features/library/library.component').then((m) => m.LibraryComponent),
  },
  {
    path: 'situational-awareness',
    title: 'Situational Awareness · DevCraft',
    loadComponent: () => import('./features/situational/situational.component').then((m) => m.SituationalComponent),
  },
  {
    path: 'settings',
    title: 'Settings · DevCraft',
    loadComponent: () => import('./features/settings/settings.component').then((m) => m.SettingsComponent),
  },
  {
    path: 'settings/agent-instructions',
    title: 'Desktop Agent Instructions · DevCraft',
    loadComponent: () => import('./features/settings/agent-instructions.component').then((m) => m.AgentInstructionsComponent),
  },
  { path: '**', redirectTo: 'board' },
];
