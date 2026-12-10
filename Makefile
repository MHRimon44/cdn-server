SERVER_PORT    ?= 5099
PUBLISH_FOLDER ?= publish

.PHONY: help dev stage prod watch build clean rebuild publish stop health

help:            ## Show all commands
	@grep -E '^[a-z-]+:.*##' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  make %-10s %s\n", $$1, $$2}'

dev:             ## Run with DEV backend   (dev-api.saraemart.com)
	dotnet run --launch-profile dev

stage:           ## Run with STAGE backend (prod.saraemart.com)
	dotnet run --launch-profile stage

prod:            ## Run with PROD backend  (prod.saralifestyle.com)
	dotnet run --launch-profile prod

watch:           ## Run DEV with auto-restart on code change
	dotnet watch run --launch-profile dev

build:           ## Build
	dotnet build

clean:           ## Delete build output
	dotnet clean
	rm -rf bin obj $(PUBLISH_FOLDER)

rebuild: clean build  ## Clean + build

publish:         ## Build release files into ./publish (set ASPNETCORE_ENVIRONMENT on the server)
	dotnet publish -c Release -o $(PUBLISH_FOLDER)

stop:            ## Stop the server (port 5099)
	@lsof -ti tcp:$(SERVER_PORT) | xargs kill 2>/dev/null && echo "stopped" || echo "not running"

health:          ## Show which environment/backend is running
	@curl -s localhost:$(SERVER_PORT)/__proxy/health && echo || echo "not running"
