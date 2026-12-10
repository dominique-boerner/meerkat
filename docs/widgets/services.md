# Services

The Services widget watches the external services your work depends on, so a failing pull or push explains itself.

## At a glance

- Watches the external services your work depends on, such as GitHub, npm, Docker Hub or Maven
  Central, by reading their status pages
- Shows a disturbance in the status bar with the incident, its latest update and the affected
  components, so a failing pull or push explains itself
- Also checks any address by its HTTP status, or any JSON endpoint by a value you name

## Adding a service

Open the settings, choose *Services* and add a service, either one of the suggestions or your own
with one of three templates:

| Template | What is requested | How the state is read |
|---|---|---|
| Status page | `<address>/api/v2/summary.json` of a status page that offers the Statuspage API | The page's indicator, the current incident, its latest update and the components |
| HTTP status | The address as given | A success status code (2xx) is fine; any other code or no answer is an outage |
| Custom JSON | The address as given | A value at a path such as `status.indicator`, compared with the values you list for green and yellow; anything else is red |

## When a service is disturbed

offers the Statuspage API, GitLab.com for one does not; use one of the other templates there.

A disturbance appears as a card in the status bar. *Mute until resolved* takes it out of the status
bar until the service is fine again. If an endpoint cannot be reached, the service keeps the state
last learned and the page says that the check failed; only for the *HTTP status* template that means
an outage. Each check is a single GET request, by default every five minutes, and nothing is sent
along.
